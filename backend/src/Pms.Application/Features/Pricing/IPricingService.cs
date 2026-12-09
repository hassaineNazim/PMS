using Pms.Domain.Entities;
using Pms.Domain.Enums;

namespace Pms.Application.Features.Pricing;

/// <summary>
/// Resolves nightly rates: seasonal rate periods over the room base price (the
/// public rate), then the rate plan adjustment when a plan is given.
/// </summary>
public interface IPricingService
{
    /// <summary>Pre-tax room charge for the stay at the public rate.</summary>
    Task<decimal> ComputeRoomTotalAsync(Room room, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default);

    /// <summary>Pre-tax room charge for the stay under a rate plan (null = public rate).</summary>
    Task<decimal> ComputeRoomTotalAsync(Room room, DateOnly checkIn, DateOnly checkOut, RatePlan? plan, CancellationToken ct = default);

    /// <summary>Effective public nightly rate for a room on a given date (seasonal override or base).</summary>
    Task<decimal> GetNightlyRateAsync(Room room, DateOnly date, CancellationToken ct = default);

    /// <summary>One price per night in [from, to) for a room type whose base price is given.</summary>
    Task<IReadOnlyList<decimal>> GetNightlyRatesAsync(RoomType type, decimal basePrice, DateOnly from, DateOnly to,
        RatePlan? plan, CancellationToken ct = default);
}
