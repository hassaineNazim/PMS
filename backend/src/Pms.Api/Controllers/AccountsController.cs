using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Accounts;
using Pms.Domain.Enums;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/accounts")]
[Authorize]
public class AccountsController(IAccountService accounts) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.ReservationsView)]
    public async Task<ActionResult<IReadOnlyList<AccountDto>>> GetAll([FromQuery] AccountType? type, CancellationToken ct)
        => Ok(await accounts.GetAllAsync(type, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AccountsView)]
    public async Task<ActionResult<AccountDto>> Get(Guid id, CancellationToken ct)
        => Ok(await accounts.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.AccountsManage)]
    public async Task<ActionResult<AccountDto>> Create(SaveAccountRequest request, CancellationToken ct)
        => Ok(await accounts.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.AccountsManage)]
    public async Task<ActionResult<AccountDto>> Update(Guid id, SaveAccountRequest request, CancellationToken ct)
        => Ok(await accounts.UpdateAsync(id, request, ct));

    [HttpGet("{id:guid}/statement")]
    [HasPermission(Permissions.AccountsView)]
    public async Task<ActionResult<StatementDto>> Statement(Guid id, CancellationToken ct)
        => Ok(await accounts.GetStatementAsync(id, ct));

    [HttpGet("aging")]
    [HasPermission(Permissions.AccountsView)]
    public async Task<ActionResult<IReadOnlyList<AgingRowDto>>> Aging(CancellationToken ct)
        => Ok(await accounts.GetAgingAsync(ct));

    [HttpPost("{id:guid}/payments")]
    [HasPermission(Permissions.ReceivablesManage)]
    public async Task<ActionResult<StatementDto>> RecordPayment(Guid id, AccountPaymentRequest request, CancellationToken ct)
        => Ok(await accounts.RecordPaymentAsync(id, request, ct));

    [HttpPost("{id:guid}/reminders")]
    [HasPermission(Permissions.ReceivablesManage)]
    public async Task<ActionResult<object>> SendReminder(Guid id, CancellationToken ct)
        => Ok(new { invoices = await accounts.SendReminderAsync(id, ct) });

    [HttpGet("commissions")]
    [HasPermission(Permissions.ReportsFinance)]
    public async Task<ActionResult<IReadOnlyList<CommissionRowDto>>> Commissions([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
        => Ok(await accounts.GetCommissionsAsync(from, to, ct));
}
