using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Enums;

namespace Pms.Application.Features.Stats;

/// <summary>
/// Computes the dashboard KPIs and the 14-day time series for the charts.
/// Aggregations are done in-memory after a scoped fetch so the same code runs on
/// PostgreSQL in production and on the EF in-memory provider in unit tests.
/// </summary>
public class StatsService(IApplicationDbContext db) : IStatsService
{
    private const int Days = 14;

    public async Task<DashboardStatsDto> GetDashboardAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startDate = today.AddDays(-(Days - 1));
        var startDateTime = new DateTimeOffset(startDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var now = DateTimeOffset.UtcNow;
        var thisMonthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var lastMonthStart = thisMonthStart.AddMonths(-1);

        // Targeted SQL queries
        var rooms = await db.Rooms.Select(r => r.Status).ToListAsync(ct);
        var guestCount = await db.Guests.CountAsync(ct);

        // Reservation counts by status in SQL
        var resStatusGroups = await db.Reservations
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        // Revenue aggregations directly in SQL
        var totalRevenue = await db.Invoices.SumAsync(i => (decimal?)i.Total, ct) ?? 0m;
        var invoiceCount = await db.Invoices.CountAsync(ct);
        var thisMonthRevenue = await db.Invoices
            .Where(i => i.CreatedAt >= thisMonthStart)
            .SumAsync(i => (decimal?)i.Total, ct) ?? 0m;
        var lastMonthRevenue = await db.Invoices
            .Where(i => i.CreatedAt >= lastMonthStart && i.CreatedAt < thisMonthStart)
            .SumAsync(i => (decimal?)i.Total, ct) ?? 0m;

        // 14-day window data only (instead of all history)
        var recentReservations = await db.Reservations
            .Where(r => r.CreatedAt >= startDateTime)
            .Select(r => r.CreatedAt)
            .ToListAsync(ct);

        var recentInvoices = await db.Invoices
            .Where(i => i.CreatedAt >= startDateTime)
            .Select(i => new { i.Total, i.CreatedAt })
            .ToListAsync(ct);

        var windowReservations = await db.Reservations
            .Where(r => (r.Status == ReservationStatus.CheckedIn || r.Status == ReservationStatus.CheckedOut)
                        && r.CheckIn <= today && r.CheckOut >= startDate)
            .Select(r => new { r.CheckIn, r.CheckOut })
            .ToListAsync(ct);

        var roomStats = BuildRoomStats(rooms);
        var reservationStats = BuildReservationStats(resStatusGroups);
        var revenueStats = new RevenueStatsDto(
            decimal.Round(totalRevenue, 2),
            decimal.Round(thisMonthRevenue, 2),
            decimal.Round(lastMonthRevenue, 2),
            Growth(thisMonthRevenue, lastMonthRevenue),
            invoiceCount > 0 ? decimal.Round(totalRevenue / invoiceCount, 2) : 0,
            invoiceCount);

        var charts = new ChartsDto(
            BuildSeries(startDate, today, day =>
                recentReservations.Count(c => DateOnly.FromDateTime(c.UtcDateTime) == day)),
            BuildSeries(startDate, today, day =>
                recentInvoices.Where(i => DateOnly.FromDateTime(i.CreatedAt.UtcDateTime) == day).Sum(i => i.Total)),
            BuildSeries(startDate, today, day =>
            {
                if (rooms.Count == 0) return 0;
                var occupied = windowReservations.Count(r => r.CheckIn <= day && r.CheckOut > day);
                return decimal.Round((decimal)occupied / rooms.Count * 100, 1);
            }),
            roomStats,
            reservationStats);

        return new DashboardStatsDto(roomStats, reservationStats, revenueStats, new GuestStatsDto(guestCount), charts);
    }

    private static RoomStatsDto BuildRoomStats(List<RoomStatus> rooms)
    {
        int total = rooms.Count;
        int occupied = rooms.Count(s => s == RoomStatus.Occupied);
        return new RoomStatsDto(
            total,
            rooms.Count(s => s == RoomStatus.Available),
            occupied,
            rooms.Count(s => s == RoomStatus.Dirty),
            rooms.Count(s => s == RoomStatus.OutOfService),
            total > 0 ? decimal.Round((decimal)occupied / total * 100, 1) : 0);
    }

    private static ReservationStatsDto BuildReservationStats(IEnumerable<dynamic> groups)
    {
        var dict = groups.ToDictionary(g => (ReservationStatus)g.Status, g => (int)g.Count);
        dict.TryGetValue(ReservationStatus.Confirmed, out var confirmed);
        dict.TryGetValue(ReservationStatus.CheckedIn, out var checkedIn);
        dict.TryGetValue(ReservationStatus.CheckedOut, out var checkedOut);
        dict.TryGetValue(ReservationStatus.Cancelled, out var cancelled);
        var total = confirmed + checkedIn + checkedOut + cancelled;
        return new ReservationStatsDto(total, confirmed, checkedIn, checkedOut, cancelled);
    }

    private static List<TimeSeriesPoint> BuildSeries(DateOnly start, DateOnly end, Func<DateOnly, decimal> value)
    {
        var points = new List<TimeSeriesPoint>();
        for (var day = start; day <= end; day = day.AddDays(1))
            points.Add(new TimeSeriesPoint(day.ToString("MMM dd"), value(day)));
        return points;
    }

    private static decimal Growth(decimal current, decimal previous) =>
        previous == 0 ? 0 : decimal.Round((current - previous) / previous * 100, 1);
}
