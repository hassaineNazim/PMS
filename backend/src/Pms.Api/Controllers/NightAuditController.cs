using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.NightAudit;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/night-audit")]
[Authorize]
public class NightAuditController(INightAuditService audit) : ControllerBase
{
    [HttpGet("precheck")]
    [HasPermission(Permissions.NightAuditView)]
    public async Task<ActionResult<NightAuditPrecheckDto>> Precheck(CancellationToken ct)
        => Ok(await audit.PrecheckAsync(ct));

    [HttpPost("run")]
    [HasPermission(Permissions.NightAuditRun)]
    public async Task<ActionResult<NightAuditDto>> Run(RunNightAuditRequest request, CancellationToken ct)
        => Ok(await audit.RunAsync(request, ct));

    [HttpGet("history")]
    [HasPermission(Permissions.NightAuditView)]
    public async Task<ActionResult<IReadOnlyList<NightAuditDto>>> History([FromQuery] int take = 60, CancellationToken ct = default)
        => Ok(await audit.GetHistoryAsync(take, ct));
}
