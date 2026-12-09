using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Features.Channels;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/channels")]
[HasPermission(Permissions.ChannelsManage)]
public class ChannelsController(IChannelService channels) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ChannelDto>>> GetAll(CancellationToken ct)
        => Ok(await channels.GetAllAsync(ct));

    [HttpPost]
    public async Task<ActionResult<ChannelDto>> Create(SaveChannelRequest request, CancellationToken ct)
        => Ok(await channels.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ChannelDto>> Update(Guid id, SaveChannelRequest request, CancellationToken ct)
        => Ok(await channels.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await channels.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/secret")]
    public async Task<ActionResult<ChannelSecretDto>> RegenerateSecret(Guid id, CancellationToken ct)
        => Ok(await channels.RegenerateSecretAsync(id, ct));

    [HttpGet("{id:guid}/messages")]
    public async Task<ActionResult<IReadOnlyList<ChannelMessageDto>>> Messages(Guid id, [FromQuery] int take = 100, CancellationToken ct = default)
        => Ok(await channels.GetMessagesAsync(id, take, ct));

    /// <summary>The availability / rates / restrictions that would be sent to the channel.</summary>
    [HttpGet("{id:guid}/ari")]
    public async Task<ActionResult<AriPayload>> Ari(Guid id, [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
        => Ok(await channels.BuildAriAsync(id, from, to, ct));

    [HttpPost("{id:guid}/push")]
    public async Task<ActionResult<PushResultDto>> Push(Guid id, [FromQuery] int days = 365, [FromQuery] bool force = true, CancellationToken ct = default)
        => Ok(await channels.PushAsync(id, days, force, ct));
}
