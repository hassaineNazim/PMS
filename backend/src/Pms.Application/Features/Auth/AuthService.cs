using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Security;
using Pms.Domain.Entities;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Auth;

public class AuthService(
    IApplicationDbContext db,
    IPasswordHasher hasher,
    IJwtTokenService jwt,
    ICurrentUser currentUser,
    ICurrentTenant currentTenant,
    IPermissionService permissions,
    ILoginThrottle throttle,
    ILoginClient client) : IAuthService
{
    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        // Users are tenant-scoped, but at login time there is no tenant context yet,
        // so we resolve across tenants by email (+ optional slug disambiguation) and
        // ignore the global query filter for this single lookup.
        var query = db.Users.IgnoreQueryFilters()
            .Where(u => u.Email == request.Email.Trim().ToLower() && u.IsActive);

        if (!string.IsNullOrWhiteSpace(request.TenantSlug))
        {
            var slug = request.TenantSlug.Trim().ToLower();
            query = query.Where(u => db.Tenants.Any(t => t.Id == u.TenantId && t.Slug == slug));
        }

        var user = await query.FirstOrDefaultAsync(ct);

        // Count per real account (not per typed slug/e-mail pair, which would give
        // several counters to the same account). Unknown e-mails are throttled too,
        // so the response does not reveal which accounts exist.
        var attempt = new LoginAttempt(
            user is null ? $"unknown:{request.Email.Trim().ToLowerInvariant()}" : $"user:{user.Id:N}",
            user is null ? null : client.GetTrustedDeviceId(user.Id),
            client.Address);
        if (await throttle.GetRetryAfterAsync(attempt, ct) is { } retryAfter)
            throw new TooManyAttemptsException(
                $"Too many failed login attempts. Try again in {Math.Ceiling(retryAfter.TotalMinutes)} minute(s).",
                retryAfter);

        if (user is null || !hasher.Verify(request.Password, user.PasswordHash))
        {
            // Not cancellable: hanging up early must not avoid being counted.
            await throttle.RegisterFailureAsync(attempt, CancellationToken.None);
            if (user is not null)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    TenantId = user.TenantId, UserId = user.Id, UserName = user.Email, Action = "login_failed",
                    EntityType = nameof(User), EntityId = user.Id, Success = false, ErrorMessage = "Bad password"
                });
                await db.SaveChangesAsync(CancellationToken.None);
            }
            throw new BusinessRuleException("Invalid email or password.");
        }
        await throttle.ResetAsync(attempt, ct);

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .Include(t => t.License)
            .FirstOrDefaultAsync(t => t.Id == user.TenantId, ct);
        if (tenant is null || !tenant.IsActive)
            throw new LicenseException("This establishment account is inactive.");
        if (tenant.License is null || !tenant.License.IsValid(DateTimeOffset.UtcNow))
            throw new LicenseException("The license for this establishment is missing or expired.");

        user.LastLoginAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = user.TenantId, UserId = user.Id, UserName = user.Email, Action = "login",
            EntityType = nameof(User), EntityId = user.Id, Details = System.Text.Json.JsonSerializer.Serialize(new { ip = client.Address })
        });
        await db.SaveChangesAsync(ct);
        client.TrustDevice(user.Id);

        var (token, expiresAt) = jwt.CreateToken(user);
        using var _ = currentTenant.BeginScope(user.TenantId);
        return new AuthResponse(token, expiresAt, await MapAsync(user, tenant, ct));
    }

    public async Task<UserDto> GetMeAsync(CancellationToken ct = default)
    {
        if (currentUser.UserId is null)
            throw new UnauthorizedException("Not authenticated.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct)
            ?? throw new NotFoundException(nameof(User), currentUser.UserId);
        var tenant = await db.TenantAsync(user.TenantId, ct);
        return await MapAsync(user, tenant, ct);
    }

    private async Task<UserDto> MapAsync(User u, Tenant t, CancellationToken ct)
    {
        var set = await permissions.GetForRoleAsync(u.Role, ct);
        return new UserDto(u.Id, u.TenantId, u.Email, u.FullName, u.Role,
            Permissions.All.Where(set.Contains).ToList(), t.Name, t.BusinessDate);
    }
}
