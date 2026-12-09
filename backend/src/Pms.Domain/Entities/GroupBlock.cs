using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// A block of rooms held for a group (seminar, wedding, tour operator) over a date
/// range. Rooms not picked up (no reservation yet) are withheld from general sale
/// until the cut-off date; the night audit then releases them.
/// </summary>
public class GroupBlock : TenantEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public Guid? CompanyAccountId { get; set; }
    public CompanyAccount? CompanyAccount { get; set; }

    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }

    public DateOnly ArrivalDate { get; set; }

    /// <summary>Exclusive, like a reservation check-out.</summary>
    public DateOnly DepartureDate { get; set; }

    /// <summary>Last day the unpicked rooms stay held.</summary>
    public DateOnly CutoffDate { get; set; }

    public GroupStatus Status { get; set; } = GroupStatus.Tentative;
    public MealPlan MealPlan { get; set; } = MealPlan.RoomOnly;

    /// <summary>Room and board of the group's reservations are billed to the company account.</summary>
    public bool RoomsBilledToAccount { get; set; }

    public string? Notes { get; set; }

    /// <summary>Set when the unpicked rooms were returned to general inventory.</summary>
    public DateTimeOffset? ReleasedAt { get; set; }

    public List<GroupBlockLine> Lines { get; set; } = [];

    /// <summary>Whether unpicked rooms are still withheld from general sale.</summary>
    public bool HoldsInventory => Status != GroupStatus.Cancelled && ReleasedAt == null;

    public bool CoversNight(DateOnly night) => night >= ArrivalDate && night < DepartureDate;
}

/// <summary>Rooms of one type held in a group block, at a negotiated nightly rate.</summary>
public class GroupBlockLine : TenantEntity
{
    public Guid GroupBlockId { get; set; }
    public GroupBlock? GroupBlock { get; set; }

    public RoomType RoomType { get; set; }
    public int Rooms { get; set; }
    public decimal RatePerNight { get; set; }
}
