using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Reservations;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReservationsController(IReservationService reservations) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<IReadOnlyList<ReservationDto>>> GetAll(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
        => Ok(await reservations.GetAllAsync(from, to, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<ReservationDto>> Get(Guid id, CancellationToken ct)
        => Ok(await reservations.GetByIdAsync(id, ct));

    [HttpPost("availability")]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<IReadOnlyList<AvailableRoomDto>>> Availability(
        AvailabilityRequest request, CancellationToken ct)
        => Ok(await reservations.GetAvailableRoomsAsync(request, ct));

    [HttpPost]
    [HasPermission(Permissions.ReservationsManage)]
    public async Task<ActionResult<ReservationDto>> Create(CreateReservationRequest request, CancellationToken ct)
    {
        var res = await reservations.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = res.Id }, res);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.ReservationsManage)]
    public async Task<ActionResult<ReservationDto>> Update(Guid id, UpdateReservationRequest request, CancellationToken ct)
        => Ok(await reservations.UpdateAsync(id, request, ct));

    /// <summary>The fee that cancelling now would cost, under the conditions of the booking.</summary>
    [HttpGet("{id:guid}/cancellation-quote")]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<CancellationQuoteDto>> CancellationQuote(Guid id, CancellationToken ct)
        => Ok(await reservations.GetCancellationQuoteAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.ReservationsManage)]
    public async Task<ActionResult<ReservationDto>> Cancel(Guid id, [FromBody] CancelReservationRequest? request, CancellationToken ct)
        => Ok(await reservations.CancelAsync(id, request, ct));

    [HttpPost("{id:guid}/no-show")]
    [HasPermission(Permissions.ReservationsManage)]
    public async Task<ActionResult<ReservationDto>> NoShow(Guid id, [FromBody] NoShowRequest? request, CancellationToken ct)
        => Ok(await reservations.MarkNoShowAsync(id, request, ct));
}
