using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Security;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Admin;

// ---------------------------------------------------------------- users

public record UserAccountDto(Guid Id, string Email, string FullName, UserRole Role, bool IsActive,
    DateTimeOffset? LastLoginAt, DateTimeOffset CreatedAt);

public record CreateUserRequest(string Email, string FullName, UserRole Role, string Password);
public record UpdateUserRequest(string FullName, UserRole Role, bool IsActive);
public record ResetPasswordRequest(string NewPassword);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public static class PasswordRules
{
    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MinimumLength(10).MaximumLength(128)
            .Must(p => p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit))
            .WithMessage("At least 10 characters with upper-case, lower-case letters and a digit.");
}

public class CreateUserValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.Password).StrongPassword();
    }
}

public class UpdateUserValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Role).IsInEnum();
    }
}

public class ResetPasswordValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordValidator() => RuleFor(x => x.NewPassword).StrongPassword();
}

public class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).StrongPassword().NotEqual(x => x.CurrentPassword)
            .WithMessage("The new password must differ from the current one.");
    }
}

public interface IUserAdminService
{
    Task<IReadOnlyList<UserAccountDto>> GetAllAsync(CancellationToken ct = default);
    Task<UserAccountDto> CreateAsync(CreateUserRequest request, CancellationToken ct = default);
    Task<UserAccountDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default);
    Task ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken ct = default);
    Task ChangeOwnPasswordAsync(ChangePasswordRequest request, CancellationToken ct = default);
}

public class UserAdminService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    ICurrentUser currentUser,
    IPasswordHasher hasher) : IUserAdminService
{
    public async Task<IReadOnlyList<UserAccountDto>> GetAllAsync(CancellationToken ct = default) =>
        (await db.Users.OrderBy(u => u.FullName).ToListAsync(ct)).Select(Map).ToList();

    public async Task<UserAccountDto> CreateAsync(CreateUserRequest r, CancellationToken ct = default)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        // E-mails are unique across establishments: login resolves the tenant from it.
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("This e-mail address is already used by an account.");
        await EnsureLicenseAllowsAnotherUserAsync(ct);

        var user = new User
        {
            TenantId = tenant.TenantId,
            Email = email,
            FullName = r.FullName.Trim(),
            Role = r.Role,
            PasswordHash = hasher.Hash(r.Password)
        };
        db.Users.Add(user);
        db.Audit(tenant.TenantId, "user_created", nameof(User), user.Id, new { user.Email, role = user.Role.ToString() });
        await db.SaveChangesAsync(ct);
        return Map(user);
    }

    public async Task<UserAccountDto> UpdateAsync(Guid id, UpdateUserRequest r, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException(nameof(User), id);
        var losesAdmin = user.Role == UserRole.Admin && user.IsActive && (r.Role != UserRole.Admin || !r.IsActive);
        if (losesAdmin && !await db.Users.AnyAsync(u => u.Id != id && u.Role == UserRole.Admin && u.IsActive, ct))
            throw new BusinessRuleException("The establishment must keep at least one active administrator.");
        if (id == currentUser.UserId && !r.IsActive)
            throw new BusinessRuleException("You cannot deactivate your own account.");
        if (!user.IsActive && r.IsActive) await EnsureLicenseAllowsAnotherUserAsync(ct);

        user.FullName = r.FullName.Trim();
        user.Role = r.Role;
        user.IsActive = r.IsActive;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(user);
    }

    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest r, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException(nameof(User), id);
        user.PasswordHash = hasher.Hash(r.NewPassword);
        user.UpdatedAt = DateTimeOffset.UtcNow;
        db.Audit(tenant.TenantId, "user_password_reset", nameof(User), id, new { user.Email });
        await db.SaveChangesAsync(ct);
    }

    public async Task ChangeOwnPasswordAsync(ChangePasswordRequest r, CancellationToken ct = default)
    {
        var id = currentUser.UserId ?? throw new UnauthorizedException("Not authenticated.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException(nameof(User), id);
        if (!hasher.Verify(r.CurrentPassword, user.PasswordHash))
            throw new BusinessRuleException("The current password is incorrect.");
        user.PasswordHash = hasher.Hash(r.NewPassword);
        user.UpdatedAt = DateTimeOffset.UtcNow;
        db.Audit(tenant.TenantId, "user_password_changed", nameof(User), id);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureLicenseAllowsAnotherUserAsync(CancellationToken ct)
    {
        var license = await db.Licenses.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.TenantId == tenant.TenantId, ct);
        if (license is { MaxUsers: > 0 } && await db.Users.CountAsync(u => u.IsActive, ct) >= license.MaxUsers)
            throw new LicenseException($"Your plan allows {license.MaxUsers} active user(s).");
    }

    private static UserAccountDto Map(User u) => new(u.Id, u.Email, u.FullName, u.Role, u.IsActive, u.LastLoginAt, u.CreatedAt);
}

// ---------------------------------------------------------------- roles

public record RolePermissionsDto(UserRole Role, bool IsCustomized, bool Locked, IReadOnlyList<string> Permissions);
public record PermissionMatrixDto(IReadOnlyList<string> AllPermissions, IReadOnlyList<RolePermissionsDto> Roles);
public record SaveRolePermissionsRequest(IReadOnlyList<string> Permissions);

public interface IRoleAdminService
{
    Task<PermissionMatrixDto> GetMatrixAsync(CancellationToken ct = default);
    Task<RolePermissionsDto> SaveAsync(UserRole role, SaveRolePermissionsRequest request, CancellationToken ct = default);
    Task<RolePermissionsDto> ResetAsync(UserRole role, CancellationToken ct = default);
}

public class RoleAdminService(IApplicationDbContext db, ICurrentTenant tenant, IPermissionService permissions) : IRoleAdminService
{
    public async Task<PermissionMatrixDto> GetMatrixAsync(CancellationToken ct = default)
    {
        var custom = await db.RolePermissionSets.Select(r => r.Role).ToListAsync(ct);
        var roles = new List<RolePermissionsDto>();
        foreach (var role in Enum.GetValues<UserRole>())
        {
            var set = await permissions.GetForRoleAsync(role, ct);
            roles.Add(new RolePermissionsDto(role, custom.Contains(role), role == UserRole.Admin,
                Permissions.All.Where(set.Contains).ToList()));
        }
        return new PermissionMatrixDto(Permissions.All, roles);
    }

    public async Task<RolePermissionsDto> SaveAsync(UserRole role, SaveRolePermissionsRequest r, CancellationToken ct = default)
    {
        if (role == UserRole.Admin) throw new BusinessRuleException("The administrator role always has every permission.");
        var unknown = r.Permissions.Except(Permissions.All).ToList();
        if (unknown.Count > 0) throw new BusinessRuleException("Unknown permission(s): " + string.Join(", ", unknown));

        var row = await db.RolePermissionSets.FirstOrDefaultAsync(x => x.Role == role, ct);
        if (row is null)
        {
            row = new RolePermissionSet { TenantId = tenant.TenantId, Role = role };
            db.RolePermissionSets.Add(row);
        }
        row.Permissions = Permissions.All.Where(r.Permissions.Contains).ToList();
        db.Audit(tenant.TenantId, "role_permissions_changed", nameof(RolePermissionSet), row.Id,
            new { role = role.ToString(), permissions = row.Permissions });
        await db.SaveChangesAsync(ct);
        return new RolePermissionsDto(role, true, false, row.Permissions);
    }

    public async Task<RolePermissionsDto> ResetAsync(UserRole role, CancellationToken ct = default)
    {
        var row = await db.RolePermissionSets.FirstOrDefaultAsync(x => x.Role == role, ct);
        if (row is not null)
        {
            db.RolePermissionSets.Remove(row);
            db.Audit(tenant.TenantId, "role_permissions_reset", nameof(RolePermissionSet), row.Id, new { role = role.ToString() });
            await db.SaveChangesAsync(ct);
        }
        return new RolePermissionsDto(role, false, role == UserRole.Admin, Permissions.DefaultsFor(role));
    }
}

// ---------------------------------------------------------------- audit log

public record AuditEntryDto(Guid Id, DateTimeOffset CreatedAt, string? UserName, string Action, string? EntityType,
    Guid? EntityId, bool Success, string? ErrorMessage, string? Details);

public record AuditQuery(DateOnly? From, DateOnly? To, string? User, string? Action, string? EntityType, Guid? EntityId,
    int Page = 1, int PageSize = 50);

public interface IAuditQueryService
{
    Task<PagedResult<AuditEntryDto>> SearchAsync(AuditQuery query, CancellationToken ct = default);
}

public class AuditQueryService(IApplicationDbContext db) : IAuditQueryService
{
    public async Task<PagedResult<AuditEntryDto>> SearchAsync(AuditQuery q, CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (q.From is DateOnly from)
        {
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(a => a.CreatedAt >= start);
        }
        if (q.To is DateOnly to)
        {
            var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(a => a.CreatedAt < end);
        }
        if (!string.IsNullOrWhiteSpace(q.User))
        {
            var u = q.User.Trim().ToLower();
            query = query.Where(a => a.UserName != null && a.UserName.ToLower().Contains(u));
        }
        if (!string.IsNullOrWhiteSpace(q.Action))
        {
            var action = q.Action.Trim().ToLower();
            query = query.Where(a => a.Action.ToLower().Contains(action));
        }
        if (!string.IsNullOrWhiteSpace(q.EntityType))
        {
            var type = q.EntityType.Trim().ToLower();
            query = query.Where(a => a.EntityType != null && a.EntityType.ToLower() == type);
        }
        if (q.EntityId is Guid id) query = query.Where(a => a.EntityId == id);

        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 200);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.CreatedAt).Skip((page - 1) * size).Take(size)
            .Select(a => new AuditEntryDto(a.Id, a.CreatedAt, a.UserName, a.Action, a.EntityType, a.EntityId,
                a.Success, a.ErrorMessage, a.Details))
            .ToListAsync(ct);
        return new PagedResult<AuditEntryDto> { Items = items, Page = page, PageSize = size, TotalCount = total };
    }
}
