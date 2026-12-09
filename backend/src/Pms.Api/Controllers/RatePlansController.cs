using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.RatePlans;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api")]
[Authorize]
public class RatePlansController(IRatePlanService plans, IInventoryService inventory) : ControllerBase
{
    [HttpGet("rate-plans")]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<IReadOnlyList<RatePlanDto>>> GetAll(CancellationToken ct)
        => Ok(await plans.GetAllAsync(ct));

    [HttpPost("rate-plans")]
    [HasPermission(Permissions.RatesManage)]
    public async Task<ActionResult<RatePlanDto>> Create(SaveRatePlanRequest request, CancellationToken ct)
        => Ok(await plans.CreateAsync(request, ct));

    [HttpPut("rate-plans/{id:guid}")]
    [HasPermission(Permissions.RatesManage)]
    public async Task<ActionResult<RatePlanDto>> Update(Guid id, SaveRatePlanRequest request, CancellationToken ct)
        => Ok(await plans.UpdateAsync(id, request, ct));

    [HttpDelete("rate-plans/{id:guid}")]
    [HasPermission(Permissions.RatesManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await plans.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("restrictions")]
    [HasPermission(Permissions.RatesView)]
    public async Task<ActionResult<IReadOnlyList<RestrictionDto>>> Restrictions([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
        => Ok(await plans.GetRestrictionsAsync(from, to, ct));

    [HttpPost("restrictions/bulk")]
    [HasPermission(Permissions.RatesManage)]
    public async Task<ActionResult<object>> ApplyRestrictions(BulkRestrictionRequest request, CancellationToken ct)
        => Ok(new { updated = await plans.ApplyRestrictionsAsync(request, ct) });

    /// <summary>Rooms per type and night: total, sold, held for groups, available.</summary>
    [HttpGet("inventory")]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<object>> Inventory([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
    {
        if (to <= from || to.DayNumber - from.DayNumber > 92)
            throw new Pms.Domain.Exceptions.BusinessRuleException("Choose a range of 1 to 92 days.");
        var cells = await inventory.GetAsync(from, to, ct);
        return Ok(cells.Select(c => new { c.Date, c.RoomType, c.Total, c.Sold, c.Held, c.Available }));
    }
}
