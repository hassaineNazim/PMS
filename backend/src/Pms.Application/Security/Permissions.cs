using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Security;

/// <summary>
/// Fine-grained permissions. Endpoints require one permission; each login role is
/// granted a set of permissions per establishment (editable by the Admin, who
/// always has all of them).
/// </summary>
public static class Permissions
{
    public const string DashboardView = "dashboard.view";
    public const string ReservationsView = "reservations.view";
    public const string ReservationsManage = "reservations.manage";
    /// <summary>Waive cancellation / no-show fees.</summary>
    public const string ReservationsWaiveFees = "reservations.waive_fees";
    /// <summary>Book despite a stay restriction (min stay, closed to arrival…).</summary>
    public const string RatesOverride = "rates.override";
    public const string FrontDeskCheckIn = "frontdesk.checkin";
    public const string GuestsView = "guests.view";
    public const string GuestsManage = "guests.manage";
    public const string GuestsDelete = "guests.delete";
    public const string FoliosView = "folios.view";
    public const string FoliosManage = "folios.manage";
    public const string ChargesPost = "charges.post";
    /// <summary>Delete same-day charges, post negative adjustments.</summary>
    public const string ChargesVoid = "charges.void";
    public const string PaymentsPost = "payments.post";
    public const string PaymentsVoid = "payments.void";
    public const string CashUse = "cash.use";
    public const string InvoicesView = "invoices.view";
    public const string InvoicesManage = "invoices.manage";
    public const string RoomsView = "rooms.view";
    public const string RoomsManage = "rooms.manage";
    public const string RoomsStatus = "rooms.status";
    public const string HousekeepingView = "housekeeping.view";
    public const string HousekeepingManage = "housekeeping.manage";
    public const string RatesView = "rates.view";
    public const string RatesManage = "rates.manage";
    public const string GroupsView = "groups.view";
    public const string GroupsManage = "groups.manage";
    public const string AccountsView = "accounts.view";
    public const string AccountsManage = "accounts.manage";
    public const string ReceivablesManage = "receivables.manage";
    public const string NightAuditView = "nightaudit.view";
    public const string NightAuditRun = "nightaudit.run";
    public const string ChannelsManage = "channels.manage";
    public const string ReportsView = "reports.view";
    public const string ReportsFinance = "reports.finance";
    public const string StaffManage = "staff.manage";
    public const string UsersManage = "users.manage";
    public const string SettingsManage = "settings.manage";
    public const string AuditView = "audit.view";

    public static readonly IReadOnlyList<string> All =
    [
        DashboardView, ReservationsView, ReservationsManage, ReservationsWaiveFees, RatesOverride,
        FrontDeskCheckIn, GuestsView, GuestsManage, GuestsDelete, FoliosView, FoliosManage,
        ChargesPost, ChargesVoid, PaymentsPost, PaymentsVoid, CashUse, InvoicesView, InvoicesManage,
        RoomsView, RoomsManage, RoomsStatus, HousekeepingView, HousekeepingManage, RatesView, RatesManage,
        GroupsView, GroupsManage, AccountsView, AccountsManage, ReceivablesManage, NightAuditView,
        NightAuditRun, ChannelsManage, ReportsView, ReportsFinance, StaffManage, UsersManage,
        SettingsManage, AuditView
    ];

    private static readonly string[] FrontOffice =
    [
        DashboardView, ReservationsView, ReservationsManage, FrontDeskCheckIn, GuestsView, GuestsManage,
        FoliosView, FoliosManage, ChargesPost, PaymentsPost, CashUse, InvoicesView, RoomsView, RoomsStatus,
        RatesView, GroupsView, AccountsView, NightAuditView, ReportsView
    ];

    /// <summary>Built-in grants used until an establishment customises a role.</summary>
    public static IReadOnlyList<string> DefaultsFor(UserRole role) => role switch
    {
        UserRole.Admin => All,
        UserRole.Manager => All.Where(p => p != UsersManage).ToList(),
        UserRole.Receptionist => FrontOffice,
        UserRole.NightAuditor => [.. FrontOffice, NightAuditRun, ChargesVoid, ReportsFinance],
        UserRole.Accountant =>
        [
            DashboardView, ReservationsView, GuestsView, FoliosView, FoliosManage, InvoicesView, InvoicesManage,
            PaymentsPost, PaymentsVoid, AccountsView, AccountsManage, ReceivablesManage, NightAuditView,
            ReportsView, ReportsFinance, RoomsView, AuditView
        ],
        UserRole.RevenueManager =>
        [
            DashboardView, ReservationsView, RatesView, RatesManage, RatesOverride, GroupsView, GroupsManage,
            ChannelsManage, AccountsView, NightAuditView, ReportsView, ReportsFinance, RoomsView
        ],
        UserRole.FoodAndBeverage => [DashboardView, ReservationsView, FoliosView, ChargesPost, RoomsView],
        UserRole.Housekeeping => [DashboardView, RoomsView, RoomsStatus, HousekeepingView, HousekeepingManage],
        _ => [DashboardView]
    };
}

public interface IPermissionService
{
    Task<IReadOnlySet<string>> GetForRoleAsync(UserRole role, CancellationToken ct = default);
    Task<bool> CurrentUserHasAsync(string permission, CancellationToken ct = default);

    /// <summary>Throws <see cref="ForbiddenException"/> when the current user lacks the permission.</summary>
    Task EnsureAsync(string permission, CancellationToken ct = default);
}

public class PermissionService(IApplicationDbContext db, ICurrentUser user) : IPermissionService
{
    public async Task<IReadOnlySet<string>> GetForRoleAsync(UserRole role, CancellationToken ct = default)
    {
        if (role == UserRole.Admin) return Permissions.All.ToHashSet();
        var custom = await db.RolePermissionSets.AsNoTracking().FirstOrDefaultAsync(r => r.Role == role, ct);
        return (custom?.Permissions ?? Permissions.DefaultsFor(role)).ToHashSet();
    }

    public async Task<bool> CurrentUserHasAsync(string permission, CancellationToken ct = default) =>
        user.Role is { } role && (await GetForRoleAsync(role, ct)).Contains(permission);

    public async Task EnsureAsync(string permission, CancellationToken ct = default)
    {
        if (!await CurrentUserHasAsync(permission, ct))
            throw new ForbiddenException($"Missing permission: {permission}.");
    }
}
