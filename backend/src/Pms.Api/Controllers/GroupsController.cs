using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Groups;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/groups")]
[Authorize]
public class GroupsController(IGroupService groups) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.GroupsView)]
    public async Task<ActionResult<IReadOnlyList<GroupDto>>> GetAll(CancellationToken ct)
        => Ok(await groups.GetAllAsync(ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.GroupsView)]
    public async Task<ActionResult<GroupDto>> Get(Guid id, CancellationToken ct)
        => Ok(await groups.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.GroupsManage)]
    public async Task<ActionResult<GroupDto>> Create(SaveGroupRequest request, CancellationToken ct)
        => Ok(await groups.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.GroupsManage)]
    public async Task<ActionResult<GroupDto>> Update(Guid id, SaveGroupRequest request, CancellationToken ct)
        => Ok(await groups.UpdateAsync(id, request, ct));

    [HttpPost("{id:guid}/rooming-list")]
    [HasPermission(Permissions.GroupsManage)]
    public async Task<ActionResult<RoomingResultDto>> RoomingList(Guid id, [FromBody] List<RoomingEntry> entries, CancellationToken ct)
        => Ok(await groups.AddRoomingListAsync(id, entries, ct));

    [HttpPost("{id:guid}/release")]
    [HasPermission(Permissions.GroupsManage)]
    public async Task<ActionResult<GroupDto>> Release(Guid id, CancellationToken ct)
        => Ok(await groups.ReleaseAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.GroupsManage)]
    public async Task<ActionResult<GroupDto>> Cancel(Guid id, CancellationToken ct)
        => Ok(await groups.CancelAsync(id, ct));
}
