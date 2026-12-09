using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Common;
using Pms.Application.Features.Admin;
using Pms.Domain.Enums;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize]
public class AdminController(IUserAdminService users, IRoleAdminService roles, IAuditQueryService audit) : ControllerBase
{
    [HttpGet("users")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<ActionResult<IReadOnlyList<UserAccountDto>>> Users(CancellationToken ct)
        => Ok(await users.GetAllAsync(ct));

    [HttpPost("users")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<ActionResult<UserAccountDto>> CreateUser(CreateUserRequest request, CancellationToken ct)
        => Ok(await users.CreateAsync(request, ct));

    [HttpPut("users/{id:guid}")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<ActionResult<UserAccountDto>> UpdateUser(Guid id, UpdateUserRequest request, CancellationToken ct)
        => Ok(await users.UpdateAsync(id, request, ct));

    [HttpPost("users/{id:guid}/password")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<IActionResult> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        await users.ResetPasswordAsync(id, request, ct);
        return NoContent();
    }

    [HttpGet("roles")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<ActionResult<PermissionMatrixDto>> Roles(CancellationToken ct)
        => Ok(await roles.GetMatrixAsync(ct));

    [HttpPut("roles/{role}")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<ActionResult<RolePermissionsDto>> SaveRole(UserRole role, SaveRolePermissionsRequest request, CancellationToken ct)
        => Ok(await roles.SaveAsync(role, request, ct));

    [HttpDelete("roles/{role}")]
    [HasPermission(Permissions.UsersManage)]
    public async Task<ActionResult<RolePermissionsDto>> ResetRole(UserRole role, CancellationToken ct)
        => Ok(await roles.ResetAsync(role, ct));

    [HttpGet("audit")]
    [HasPermission(Permissions.AuditView)]
    public async Task<ActionResult<PagedResult<AuditEntryDto>>> Audit([FromQuery] AuditQuery query, CancellationToken ct)
        => Ok(await audit.SearchAsync(query, ct));
}
