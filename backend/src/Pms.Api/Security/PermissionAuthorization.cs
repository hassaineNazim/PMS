using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Pms.Api.Security;

/// <summary>
/// Requires a permission (see <see cref="Permissions"/>) instead of a fixed role list:
/// what each role may do is configurable per establishment.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(string permission) : AuthorizeAttribute(PermissionPolicy.Prefix + permission);

public static class PermissionPolicy
{
    public const string Prefix = "perm:";
}

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

/// <summary>Builds the "perm:xxx" policies on demand; other names go to the default provider.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(PermissionPolicy.Prefix, StringComparison.Ordinal))
            return await base.GetPolicyAsync(policyName);
        var permission = policyName[PermissionPolicy.Prefix.Length..];
        if (!Permissions.All.Contains(permission))
            throw new InvalidOperationException($"Unknown permission '{permission}'.");
        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(permission))
            .Build();
    }
}

/// <summary>Checks the permission against the role grants of the current establishment.</summary>
public sealed class PermissionHandler(IPermissionService permissions) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return;
        if (await permissions.CurrentUserHasAsync(requirement.Permission))
            context.Succeed(requirement);
    }
}
