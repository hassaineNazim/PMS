using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Billing;
using Pms.Application.Features.Payments;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api")]
[Authorize]
public class PaymentsController(IPaymentService payments, IFolioService folio) : ControllerBase
{
    [HttpGet("reservations/{reservationId:guid}/folio")]
    [HasPermission(Permissions.FoliosView)]
    public async Task<ActionResult<FolioDto>> Folio(Guid reservationId, CancellationToken ct)
        => Ok(await folio.GetAsync(reservationId, ct));

    /// <summary>Opens another folio window on the stay (e.g. extras paid by the guest, room paid by the company).</summary>
    [HttpPost("reservations/{reservationId:guid}/folios")]
    [HasPermission(Permissions.FoliosManage)]
    public async Task<ActionResult<FolioDto>> CreateFolio(Guid reservationId, CreateFolioRequest request, CancellationToken ct)
        => Ok(await folio.CreateFolioAsync(reservationId, request, ct));

    [HttpPut("reservations/{reservationId:guid}/stay-folio")]
    [HasPermission(Permissions.FoliosManage)]
    public async Task<ActionResult<FolioDto>> RouteStay(Guid reservationId, RouteStayRequest request, CancellationToken ct)
        => Ok(await folio.RouteStayAsync(reservationId, request.FolioId, ct));

    [HttpPut("charges/{chargeId:guid}/folio")]
    [HasPermission(Permissions.FoliosManage)]
    public async Task<ActionResult<FolioDto>> MoveCharge(Guid chargeId, MoveChargeRequest request, CancellationToken ct)
        => Ok(await folio.MoveChargeAsync(chargeId, request.FolioId, ct));

    /// <summary>Deferred billing: the folio balance becomes a receivable of its company account.</summary>
    [HttpPost("folios/{folioId:guid}/transfer-to-account")]
    [HasPermission(Permissions.ReceivablesManage)]
    public async Task<ActionResult<FolioDto>> TransferToAccount(Guid folioId, CancellationToken ct)
        => Ok(await folio.TransferToAccountAsync(folioId, ct));

    [HttpPost("reservations/{reservationId:guid}/invoices")]
    [HasPermission(Permissions.FoliosManage)]
    public async Task<ActionResult<FolioDto>> IssueInvoices(Guid reservationId, CancellationToken ct)
    {
        await folio.IssueInvoicesAsync(reservationId, ct);
        await folio.RefreshInvoiceAsync(reservationId, ct);
        return Ok(await folio.GetAsync(reservationId, ct));
    }

    [HttpPost("payments")]
    [HasPermission(Permissions.PaymentsPost)]
    public async Task<ActionResult<PaymentResultDto>> Record(RecordPaymentRequest request, CancellationToken ct)
        => Ok(await payments.RecordAsync(request, ct));

    [HttpDelete("payments/{id:guid}")]
    [HasPermission(Permissions.PaymentsVoid)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await payments.DeleteAsync(id, ct);
        return NoContent();
    }
}
