using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Application.Features.Channels;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Integrations.Channels;

/// <summary>
/// Pushes availability, rates and restrictions to every active channel with a push
/// URL every few minutes. Unchanged payloads are skipped by the channel service.
/// </summary>
public class ChannelSyncService(IServiceScopeFactory scopes, ILogger<ChannelSyncService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the API start (migrations, seed) before the first round.
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try { await SyncAllAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Channel ARI sync round failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SyncAllAsync(CancellationToken ct)
    {
        List<(Guid TenantId, Guid ChannelId)> targets;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            targets = (await db.Channels.IgnoreQueryFilters()
                    .Where(c => c.IsActive && c.PushUrl != null)
                    .Select(c => new { c.TenantId, c.Id }).ToListAsync(ct))
                .Select(c => (c.TenantId, c.Id)).ToList();
        }

        foreach (var (tenantId, channelId) in targets)
        {
            await using var scope = scopes.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<ICurrentTenant>();
            using var _ = tenant.BeginScope(tenantId);
            try
            {
                var result = await scope.ServiceProvider.GetRequiredService<IChannelService>()
                    .PushAsync(channelId, 365, force: false, ct);
                if (!result.Success) logger.LogWarning("ARI push to channel {Channel} failed: {Error}", channelId, result.Error);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "ARI push to channel {Channel} failed", channelId);
            }
        }
    }
}
