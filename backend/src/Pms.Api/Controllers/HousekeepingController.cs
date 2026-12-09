using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Housekeeping;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/housekeeping")]
[Authorize]
public class HousekeepingController(IHousekeepingService housekeeping) : ControllerBase
{
    [HttpGet("board")]
    [HasPermission(Permissions.HousekeepingView)]
    public async Task<ActionResult<IReadOnlyList<HousekeepingRoomDto>>> Board(CancellationToken ct)
        => Ok(await housekeeping.GetBoardAsync(ct));

    [HttpPut("{roomId:guid}/assign")]
    [HasPermission(Permissions.HousekeepingManage)]
    public async Task<ActionResult<HousekeepingRoomDto>> Assign(Guid roomId, AssignRequest request, CancellationToken ct)
        => Ok(await housekeeping.AssignAsync(roomId, request, ct));

    [HttpPut("{roomId:guid}/status")]
    [HasPermission(Permissions.HousekeepingManage)]
    public async Task<ActionResult<HousekeepingRoomDto>> SetStatus(Guid roomId, SetHousekeepingStatusRequest request, CancellationToken ct)
        => Ok(await housekeeping.SetStatusAsync(roomId, request, ct));
}
