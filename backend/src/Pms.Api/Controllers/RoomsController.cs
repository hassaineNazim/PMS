using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Rooms;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RoomsController(IRoomService rooms, IPermissionService permissions) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.RoomsView)]
    public async Task<ActionResult<IReadOnlyList<RoomDto>>> GetAll(CancellationToken ct)
        => Ok(await rooms.GetAllAsync(ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.RoomsView)]
    public async Task<ActionResult<RoomDto>> Get(Guid id, CancellationToken ct)
        => Ok(await rooms.GetByIdAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.RoomsManage)]
    public async Task<ActionResult<RoomDto>> Create(CreateRoomRequest request, CancellationToken ct)
    {
        var room = await rooms.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = room.Id }, room);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.RoomsStatus)]
    public async Task<ActionResult<RoomDto>> Update(Guid id, UpdateRoomRequest request, CancellationToken ct)
    {
        // Without rooms.manage (housekeeping, front desk) only the status may change.
        if (!await permissions.CurrentUserHasAsync(Permissions.RoomsManage, ct))
        {
            var current = await rooms.GetByIdAsync(id, ct);
            var asSent = new RoomDto(current.Id, request.Number.Trim(), request.Type, current.Status, request.Floor,
                request.Capacity, request.PricePerNight, request.Description);
            if (asSent != current)
                throw new Pms.Domain.Exceptions.ForbiddenException("You may only change the room status.");
        }
        return Ok(await rooms.UpdateAsync(id, request, ct));
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.RoomsManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await rooms.DeleteAsync(id, ct);
        return NoContent();
    }
}
