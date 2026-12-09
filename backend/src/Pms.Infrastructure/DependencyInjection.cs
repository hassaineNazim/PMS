using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pms.Application.Common;
using Pms.Application.Integrations;
using Pms.Application.Features.Channels;
using Pms.Infrastructure.Integrations.Display;
using Pms.Infrastructure.Integrations.Channels;
using Pms.Infrastructure.Integrations.Notifications;
using Pms.Infrastructure.Integrations.Pdf;
using Pms.Infrastructure.MultiTenancy;
using Pms.Infrastructure.Persistence;
using Pms.Infrastructure.Security;

namespace Pms.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Default")
            ?? "Host=localhost;Port=5432;Database=pms;Username=postgres;Password=postgres";

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
                   .UseSnakeCaseNamingConvention());

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        // Multi-tenancy: register the concrete holder once, expose it via the interface.
        services.AddScoped<CurrentTenant>();
        services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());

        // Security
        services.Configure<JwtOptions>(config.GetSection(JwtOptions.SectionName));
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<DeviceTokenService>();
        services.AddScoped<ILoginThrottle, LoginThrottle>();

        // Invoicing & documents
        services.AddSingleton<IInvoiceDocumentGenerator, QuestPdfInvoiceGenerator>();
        services.AddSingleton<IPoliceFormGenerator, QuestPdfPoliceFormGenerator>();

        // Guest notifications (SMS/email abstraction; logs by default)
        services.AddSingleton<INotificationProvider, LogNotificationProvider>();

        // In-room display / IPTV (LG by default, no-op otherwise) — chosen by config.
        services.Configure<DisplayOptions>(config.GetSection(DisplayOptions.SectionName));
        var displayProvider = config.GetSection(DisplayOptions.SectionName)["Provider"]?.ToLowerInvariant();
        if (displayProvider == "lg")
        {
            services.AddHttpClient<IDisplayProvider, LgProCentricDisplayProvider>(c =>
                c.Timeout = TimeSpan.FromSeconds(5));
        }
        else
        {
            services.AddScoped<IDisplayProvider, NullDisplayProvider>();
        }

        // Channel manager: signed ARI pushes + periodic sync
        services.AddHttpClient<IChannelPushClient, HttpChannelPushClient>(c => c.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        if (config.GetValue("Channels:SyncEnabled", true))
            services.AddHostedService<ChannelSyncService>();

        services.AddScoped<DbInitializer>();

        return services;
    }
}
