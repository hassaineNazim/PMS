using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pms.Application.Features.Accounts;
using Pms.Application.Features.Admin;
using Pms.Application.Features.Auth;
using Pms.Application.Features.Billing;
using Pms.Application.Features.BookingEngine;
using Pms.Application.Features.CashRegister;
using Pms.Application.Features.Channels;
using Pms.Application.Features.Charges;
using Pms.Application.Features.CheckIn;
using Pms.Application.Features.Groups;
using Pms.Application.Features.Guests;
using Pms.Application.Features.Housekeeping;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.Invoices;
using Pms.Application.Features.NightAudit;
using Pms.Application.Features.Payments;
using Pms.Application.Features.Pricing;
using Pms.Application.Features.RatePlans;
using Pms.Application.Features.Rates;
using Pms.Application.Features.Reports;
using Pms.Application.Features.Reservations;
using Pms.Application.Features.Rooms;
using Pms.Application.Features.Settings;
using Pms.Application.Features.Staff;
using Pms.Application.Features.Stats;
using Pms.Application.Security;

namespace Pms.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IRoomService, RoomService>();
        services.AddScoped<IGuestService, GuestService>();
        services.AddScoped<IReservationService, ReservationService>();
        services.AddScoped<ICheckInService, CheckInService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<IStatsService, StatsService>();

        // Commercial modules
        services.AddScoped<IPricingService, PricingService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IChargeService, ChargeService>();
        services.AddScoped<IFolioService, FolioService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<ICashRegisterService, CashRegisterService>();
        services.AddScoped<IRateService, RateService>();
        services.AddScoped<IHousekeepingService, HousekeepingService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IReportService, ReportService>();

        // Hotel operations (5-star features)
        services.AddScoped<IRatePlanService, RatePlanService>();
        services.AddScoped<INightAuditService, NightAuditService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IGroupService, GroupService>();
        services.AddScoped<IBookingEngineService, BookingEngineService>();
        services.AddScoped<IChannelService, ChannelService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<IRoleAdminService, RoleAdminService>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();

        return services;
    }
}
