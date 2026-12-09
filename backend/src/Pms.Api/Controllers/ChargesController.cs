using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Charges;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/charges")]
[Authorize]
public class ChargesController(IChargeService charges) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.FoliosView)]
    public async Task<ActionResult<IReadOnlyList<ChargeDto>>> ForReservation([FromQuery] Guid reservationId, CancellationToken ct)
        => Ok(await charges.GetForReservationAsync(reservationId, ct));

    [HttpPost]
    [HasPermission(Permissions.ChargesPost)]
    public async Task<ActionResult<ChargeDto>> Create(CreateChargeRequest request, CancellationToken ct)
        => Ok(await charges.CreateAsync(request, ct));

    /// <summary>Voiding is checked in the service (charges.void, or reservations.waive_fees for fees).</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.ChargesPost)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await charges.DeleteAsync(id, ct);
        return NoContent();
    }
}
