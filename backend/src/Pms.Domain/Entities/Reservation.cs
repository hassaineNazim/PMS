using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// A room booking over a [CheckIn, CheckOut) date range. Overlap protection is
/// enforced at three levels: application validation, an EF transaction, and a
/// PostgreSQL EXCLUDE constraint (the ultimate guarantee against double-booking
/// even under concurrent receptionists).
/// </summary>
public class Reservation : TenantEntity
{
    public Guid GuestId { get; set; }
    public Guest? Guest { get; set; }

    public Guid RoomId { get; set; }
    public Room? Room { get; set; }

    /// <summary>Inclusive arrival date.</summary>
    public DateOnly CheckIn { get; set; }

    /// <summary>Exclusive departure date (guest leaves the morning of CheckOut).</summary>
    public DateOnly CheckOut { get; set; }

    public ReservationStatus Status { get; set; } = ReservationStatus.Confirmed;

    public int Adults { get; set; } = 1;
    public int Children { get; set; }
    public string? AccompanyingGuests { get; set; }
    public string? Notes { get; set; }
    public string? Source { get; set; }

    /// <summary>Board / meal plan (formule de pension) — the TV-driven signature feature.</summary>
    public MealPlan MealPlan { get; set; } = MealPlan.RoomOnly;

    /// <summary>Per-person, per-night meal supplement snapshot at booking time.</summary>
    public decimal MealPlanSupplement { get; set; }

    /// <summary>Total room charge captured at booking time (nights × price), pre-tax.</summary>
    public decimal TotalAmount { get; set; }

    /// <summary>Short reference given to the guest / channel (e.g. R7K2M9QX).</summary>
    public string? ConfirmationCode { get; set; }

    // ---- Commercial context ----
    public Guid? RatePlanId { get; set; }
    public RatePlan? RatePlan { get; set; }

    /// <summary>Fixed nightly rate (group, channel) that overrides the rate plan pricing.</summary>
    public decimal? NegotiatedRate { get; set; }

    /// <summary>Company the stay is booked for (corporate rate, deferred billing).</summary>
    public Guid? CompanyAccountId { get; set; }
    public CompanyAccount? CompanyAccount { get; set; }

    /// <summary>Agency / tour operator that brought the booking (commission).</summary>
    public Guid? AgencyAccountId { get; set; }
    public CompanyAccount? AgencyAccount { get; set; }

    public Guid? GroupBlockId { get; set; }
    public GroupBlock? GroupBlock { get; set; }

    public Guid? ChannelId { get; set; }
    public Channel? Channel { get; set; }

    /// <summary>Booking id at the channel, for idempotent modifications.</summary>
    public string? ExternalReference { get; set; }

    // ---- Guarantee & deposit ----
    public GuaranteeType GuaranteeType { get; set; } = GuaranteeType.None;

    /// <summary>Free reference (e.g. "Visa ****1234 exp. 08/28"). Never a full card number.</summary>
    public string? GuaranteeReference { get; set; }

    public decimal DepositRequired { get; set; }
    public DateOnly? DepositDueDate { get; set; }

    // ---- Conditions snapshotted from the rate plan at booking ----
    /// <summary>Non-refundable rate: the cancellation penalty applies whatever the date.</summary>
    public bool NonRefundable { get; set; }
    public int CancellationDeadlineHours { get; set; }
    public StayAmountRule CancellationPenalty { get; set; } = StayAmountRule.None;
    public decimal CancellationPenaltyPercent { get; set; }
    public StayAmountRule NoShowPenalty { get; set; } = StayAmountRule.None;
    public decimal NoShowPenaltyPercent { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }

    /// <summary>Cancellation or no-show fee charged.</summary>
    public decimal CancellationFee { get; set; }

    /// <summary>Folio receiving the room and board amounts (null = main folio).</summary>
    public Guid? RoomFolioId { get; set; }

    public int Nights => Math.Max(1, CheckOut.DayNumber - CheckIn.DayNumber);

    public int Occupants => Math.Max(1, Adults + Children);

    /// <summary>Meal plan charge = nights × occupants × supplement.</summary>
    public decimal MealPlanTotal => decimal.Round(Nights * Occupants * MealPlanSupplement, 2);

    /// <summary>Pre-tax room + board amount of the stay.</summary>
    public decimal StayTotal => TotalAmount + MealPlanTotal;

    /// <summary>A cancelled or no-show booking is not billed its stay, only its fee.</summary>
    public bool BillsStay => Status is not (ReservationStatus.Cancelled or ReservationStatus.NoShow);

    /// <summary>Statuses that actually occupy the room for overlap purposes.</summary>
    public static readonly ReservationStatus[] BlockingStatuses =
        [ReservationStatus.Confirmed, ReservationStatus.CheckedIn];
}
