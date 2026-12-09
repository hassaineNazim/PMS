using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// The closing of one business day (clôture de journée / night audit): a snapshot
/// of the day's figures. Once a day is closed, its charges and payments can no
/// longer be changed — only corrected by a new entry on the open day.
/// </summary>
public class NightAudit : TenantEntity
{
    public DateOnly BusinessDate { get; set; }
    public DateTimeOffset CompletedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UserId { get; set; }
    public string UserName { get; set; } = string.Empty;

    public int RoomsAvailable { get; set; }
    public int RoomsOccupied { get; set; }
    public int Arrivals { get; set; }
    public int Departures { get; set; }
    public int NoShows { get; set; }
    public int Cancellations { get; set; }

    public decimal RoomRevenue { get; set; }
    public decimal MealPlanRevenue { get; set; }
    public decimal ExtrasRevenue { get; set; }
    public decimal PaymentsTotal { get; set; }

    public decimal OccupancyRate { get; set; }
    /// <summary>ADR — average room revenue per occupied room.</summary>
    public decimal AverageDailyRate { get; set; }
    /// <summary>RevPAR — room revenue per available room.</summary>
    public decimal RevPar { get; set; }

    /// <summary>Breakdowns (payments by method, extras by category…) as JSON.</summary>
    public string? Details { get; set; }
}

/// <summary>
/// Permissions granted to a login role in one establishment. When no row exists
/// for a role, the built-in defaults apply. The Admin role always has every
/// permission.
/// </summary>
public class RolePermissionSet : TenantEntity
{
    public UserRole Role { get; set; }
    public List<string> Permissions { get; set; } = [];
}
