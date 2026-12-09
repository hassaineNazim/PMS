using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// A sellable price/condition package (tarif public, non remboursable, entreprise,
/// forfait…). The nightly price is derived from the seasonal/base rate of the room,
/// adjusted by a percentage and/or an amount. The plan also carries the booking
/// conditions (stay length, advance booking, guarantee, deposit, cancellation and
/// no-show penalties) that are snapshotted on each reservation.
/// </summary>
public class RatePlan : TenantEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public RatePlanKind Kind { get; set; } = RatePlanKind.Public;
    public bool IsActive { get; set; } = true;

    /// <summary>Sold on the online booking engine and distribution channels.</summary>
    public bool IsPublic { get; set; } = true;

    /// <summary>Signed adjustment on the public rate, e.g. −10 for 10 % off.</summary>
    public decimal PriceAdjustmentPercent { get; set; }

    /// <summary>Signed amount added per night after the percentage.</summary>
    public decimal PriceAdjustmentAmount { get; set; }

    /// <summary>Board included in the price (forfait): no meal supplement is charged on top.</summary>
    public MealPlan? IncludedMealPlan { get; set; }

    public int MinNights { get; set; } = 1;
    public int? MaxNights { get; set; }

    /// <summary>Minimum days between booking and arrival (early booking).</summary>
    public int MinAdvanceDays { get; set; }

    /// <summary>Corporate rate reserved to one company account (null = anyone).</summary>
    public Guid? CompanyAccountId { get; set; }

    // ---- Conditions (snapshotted on the reservation at booking) ----
    public bool RequiresGuarantee { get; set; }

    /// <summary>Free cancellation until this many hours before the arrival check-in time.</summary>
    public int CancellationDeadlineHours { get; set; } = 24;
    public StayAmountRule CancellationPenalty { get; set; } = StayAmountRule.FirstNight;
    public decimal CancellationPenaltyPercent { get; set; }
    public StayAmountRule NoShowPenalty { get; set; } = StayAmountRule.FirstNight;
    public decimal NoShowPenaltyPercent { get; set; }
    public StayAmountRule DepositRule { get; set; } = StayAmountRule.None;
    public decimal DepositPercent { get; set; }

    /// <summary>Days after booking by which the deposit is due (capped at the arrival date).</summary>
    public int DepositDueDays { get; set; } = 3;

    /// <summary>Nightly price of this plan for a given public (seasonal/base) nightly rate.</summary>
    public decimal ApplyTo(decimal publicNightlyRate) =>
        Math.Max(0m, decimal.Round(publicNightlyRate * (1 + PriceAdjustmentPercent / 100m) + PriceAdjustmentAmount, 2));
}

/// <summary>
/// Yield restriction for one date, optionally limited to a rate plan and/or a room
/// type: minimum/maximum stay (evaluated on the arrival date), closed to arrival,
/// closed to departure, stop sell.
/// </summary>
public class RateRestriction : TenantEntity
{
    public DateOnly Date { get; set; }

    /// <summary>Null = every rate plan.</summary>
    public Guid? RatePlanId { get; set; }

    /// <summary>Null = every room type.</summary>
    public RoomType? RoomType { get; set; }

    public int? MinStay { get; set; }
    public int? MaxStay { get; set; }
    public bool ClosedToArrival { get; set; }
    public bool ClosedToDeparture { get; set; }
    public bool StopSell { get; set; }

    public bool AppliesTo(Guid? ratePlanId, RoomType type) =>
        (RatePlanId == null || RatePlanId == ratePlanId) && (RoomType == null || RoomType == type);
}

/// <summary>Pure helpers for amounts derived from a stay (penalties, deposits).</summary>
public static class StayAmount
{
    /// <param name="stayTotal">Pre-tax room + board total of the stay.</param>
    /// <param name="nights">Number of nights (at least 1).</param>
    public static decimal Compute(StayAmountRule rule, decimal percent, decimal stayTotal, int nights) => rule switch
    {
        StayAmountRule.FirstNight => decimal.Round(stayTotal / Math.Max(1, nights), 2),
        StayAmountRule.Percent => decimal.Round(stayTotal * Math.Clamp(percent, 0m, 100m) / 100m, 2),
        StayAmountRule.FullStay => decimal.Round(stayTotal, 2),
        _ => 0m
    };
}
