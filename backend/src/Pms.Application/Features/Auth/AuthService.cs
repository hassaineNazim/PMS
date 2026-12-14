using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Auth;

public class AuthService(
    IApplicationDbContext db,
    IPasswordHasher hasher,
    IJwtTokenService jwt,
    ICurrentUser currentUser) : IAuthService
{
    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLower();
        var matchingUsers = await db.Users.IgnoreQueryFilters()
            .Where(u => u.Email == normalizedEmail && u.IsActive)
            .ToListAsync(ct);

        if (matchingUsers.Count == 0)
            throw new BusinessRuleException("Invalid email or password.");

        Pms.Domain.Entities.User? user;
        if (matchingUsers.Count > 1)
        {
            if (string.IsNullOrWhiteSpace(request.TenantSlug))
            {
                throw new BusinessRuleException("Multiple hotel accounts found for this email. Please specify your hotel identifier (slug).");
            }
            var slug = request.TenantSlug.Trim().ToLower();
            var tenantIds = await db.Tenants.IgnoreQueryFilters()
                .Where(t => t.Slug == slug)
                .Select(t => t.Id)
                .ToListAsync(ct);

            user = matchingUsers.FirstOrDefault(u => tenantIds.Contains(u.TenantId));
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.TenantSlug))
            {
                var slug = request.TenantSlug.Trim().ToLower();
                var tenantExists = await db.Tenants.IgnoreQueryFilters()
                    .AnyAsync(t => t.Id == matchingUsers[0].TenantId && t.Slug == slug, ct);
                if (!tenantExists)
                    throw new BusinessRuleException("Invalid email, password, or hotel identifier.");
            }
            user = matchingUsers[0];
        }

        if (user is null || !hasher.Verify(request.Password, user.PasswordHash))
            throw new BusinessRuleException("Invalid email or password.");

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .Include(t => t.License)
            .FirstOrDefaultAsync(t => t.Id == user.TenantId, ct);
        if (tenant is null || !tenant.IsActive)
            throw new LicenseException("This establishment account is inactive.");
        if (tenant.License is null || !tenant.License.IsValid(DateTimeOffset.UtcNow))
            throw new LicenseException("The license for this establishment is missing or expired.");

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var (token, expiresAt) = jwt.CreateToken(user);
        return new AuthResponse(token, expiresAt, Map(user));
    }

    public async Task<UserDto> GetMeAsync(CancellationToken ct = default)
    {
        if (currentUser.UserId is null)
            throw new BusinessRuleException("Not authenticated.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct)
            ?? throw new NotFoundException(nameof(Pms.Domain.Entities.User), currentUser.UserId);
        return Map(user);
    }

    private static UserDto Map(Pms.Domain.Entities.User u) =>
        new(u.Id, u.TenantId, u.Email, u.FullName, u.Role);
}
