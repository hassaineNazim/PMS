using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Enums;

namespace Pms.Application.Features.Pricing;

public class PricingService(IApplicationDbContext db) : IPricingService
{
    public Task<decimal> ComputeRoomTotalAsync(Room room, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default) =>
        ComputeRoomTotalAsync(room, checkIn, checkOut, null, ct);

    public async Task<decimal> ComputeRoomTotalAsync(Room room, DateOnly checkIn, DateOnly checkOut, RatePlan? plan, CancellationToken ct = default)
    {
        var nightly = await GetNightlyRatesAsync(room.Type, room.PricePerNight, checkIn, checkOut, plan, ct);
        return decimal.Round(nightly.Sum(), 2);
    }

    public async Task<decimal> GetNightlyRateAsync(Room room, DateOnly date, CancellationToken ct = default)
    {
        var periods = await LoadPeriodsAsync(date, date.AddDays(1), ct);
        return Resolve(room.Type, room.PricePerNight, date, periods);
    }

    public async Task<IReadOnlyList<decimal>> GetNightlyRatesAsync(RoomType type, decimal basePrice, DateOnly from, DateOnly to,
        RatePlan? plan, CancellationToken ct = default)
    {
        var periods = await LoadPeriodsAsync(from, to, ct);
        var rates = new List<decimal>();
        for (var day = from; day < to; day = day.AddDays(1))
        {
            var publicRate = Resolve(type, basePrice, day, periods);
            rates.Add(plan?.ApplyTo(publicRate) ?? publicRate);
        }
        return rates;
    }

    private async Task<List<RatePeriod>> LoadPeriodsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.RatePeriods
            .Where(p => p.StartDate < to && p.EndDate >= from)
            .OrderByDescending(p => p.Priority)
            .ToListAsync(ct);

    private static decimal Resolve(RoomType type, decimal basePrice, DateOnly day, List<RatePeriod> periods)
    {
        var match = periods.FirstOrDefault(p => (p.RoomType == null || p.RoomType == type) && p.Covers(day));
        return match?.PricePerNight ?? basePrice;
    }
}
