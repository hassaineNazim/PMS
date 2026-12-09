using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Reservations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;
using NightAuditEntity = Pms.Domain.Entities.NightAudit;

namespace Pms.Application.Features.NightAudit;

public record PendingStayDto(Guid ReservationId, string? ConfirmationCode, string GuestName, string RoomNumber,
    DateOnly CheckIn, DateOnly CheckOut, ReservationStatus Status, GuaranteeType GuaranteeType,
    decimal DepositRequired, decimal DepositPaid, DateOnly? DepositDueDate);

public record NightAuditPrecheckDto(
    DateOnly BusinessDate,
    DateOnly LocalDate,
    bool DayIsOver,
    IReadOnlyList<PendingStayDto> PendingArrivals,
    IReadOnlyList<PendingStayDto> PendingDepartures,
    IReadOnlyList<PendingStayDto> OverdueDeposits,
    int OpenCashSessions,
    IReadOnlyList<string> GroupsToRelease);

public record RunNightAuditRequest(bool MarkNoShows = true);

public record NightAuditDto(
    Guid Id, DateOnly BusinessDate, DateTimeOffset CompletedAt, string UserName,
    int RoomsAvailable, int RoomsOccupied, int Arrivals, int Departures, int NoShows, int Cancellations,
    decimal RoomRevenue, decimal MealPlanRevenue, decimal ExtrasRevenue, decimal PaymentsTotal,
    decimal OccupancyRate, decimal AverageDailyRate, decimal RevPar, JsonElement? Details);

public interface INightAuditService
{
    Task<NightAuditPrecheckDto> PrecheckAsync(CancellationToken ct = default);

    /// <summary>
    /// Closes the open business day: no-shows, day figures, group releases, then the
    /// business date moves to the next day. Refused while departures are pending.
    /// </summary>
    Task<NightAuditDto> RunAsync(RunNightAuditRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<NightAuditDto>> GetHistoryAsync(int take = 60, CancellationToken ct = default);
}

public class NightAuditService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    ICurrentUser user,
    IReservationService reservations,
    TimeProvider clock) : INightAuditService
{
    /// <summary>A business day can be closed from this local time on that day (or any time after).</summary>
    public static readonly TimeOnly EarliestCloseTime = new(20, 0);

    private static bool DayCanBeClosed(DateOnly day, DateTime nowLocal) => nowLocal >= day.ToDateTime(EarliestCloseTime);

    public async Task<NightAuditPrecheckDto> PrecheckAsync(CancellationToken ct = default)
    {
        var t = await db.TenantAsync(tenant.TenantId, ct);
        var day = t.BusinessDate;
        var nowLocal = t.LocalNow(clock.GetUtcNow());
        var localDate = DateOnly.FromDateTime(nowLocal);

        var arrivals = await PendingArrivalsAsync(day, ct);
        var departures = await PendingDeparturesAsync(day, ct);

        var depositRows = await db.Reservations.Include(r => r.Guest).Include(r => r.Room)
            .Where(r => r.Status == ReservationStatus.Confirmed && r.DepositRequired > 0
                        && r.DepositDueDate != null && r.DepositDueDate <= day)
            .ToListAsync(ct);
        var paid = await PaidAsync(depositRows.Select(r => r.Id).ToList(), ct);
        var overdue = depositRows.Where(r => paid.GetValueOrDefault(r.Id) < r.DepositRequired)
            .Select(r => Map(r, paid.GetValueOrDefault(r.Id))).ToList();

        var openCash = await db.CashSessions.CountAsync(s => s.Status == CashSessionStatus.Open, ct);
        var groups = await db.GroupBlocks
            .Where(g => g.Status != GroupStatus.Cancelled && g.ReleasedAt == null && g.CutoffDate <= day)
            .Select(g => g.Code + " — " + g.Name).ToListAsync(ct);

        var arrivalPaid = await PaidAsync(arrivals.Select(r => r.Id).ToList(), ct);
        return new NightAuditPrecheckDto(day, localDate, DayCanBeClosed(day, nowLocal),
            arrivals.Select(r => Map(r, arrivalPaid.GetValueOrDefault(r.Id))).ToList(),
            departures.Select(r => Map(r, 0)).ToList(),
            overdue, openCash, groups);
    }

    public async Task<NightAuditDto> RunAsync(RunNightAuditRequest request, CancellationToken ct = default)
    {
        NightAuditEntity audit = null!;
        await db.ExecuteInTransactionAsync(async token =>
        {
            // One audit at a time per establishment (plus a unique index per day).
            await db.LockAsync($"night-audit:{tenant.TenantId}", token);
            var t = await db.TenantAsync(tenant.TenantId, token);
            var day = t.BusinessDate;
            var nowLocal = t.LocalNow(clock.GetUtcNow());
            if (!DayCanBeClosed(day, nowLocal))
                throw new BusinessRuleException(
                    $"The business day {day:yyyy-MM-dd} is not over yet: it can be closed from {EarliestCloseTime:HH:mm} (local time now {nowLocal:yyyy-MM-dd HH:mm}).");

            var departures = await PendingDeparturesAsync(day, token);
            if (departures.Count > 0)
                throw new BusinessRuleException("Departures not processed: rooms " +
                    string.Join(", ", departures.Select(r => r.Room?.Number)) +
                    ". Check the guests out or extend their stays first.");

            var arrivals = await PendingArrivalsAsync(day, token);
            if (arrivals.Count > 0)
            {
                if (!request.MarkNoShows)
                    throw new BusinessRuleException("Arrivals not processed: rooms " +
                        string.Join(", ", arrivals.Select(r => r.Room?.Number)) +
                        ". Check them in, cancel them or mark them as no-show.");
                foreach (var r in arrivals)
                    await reservations.MarkNoShowBySystemAsync(r.Id, token);
            }

            audit = await BuildFiguresAsync(t, day, token);

            var toRelease = await db.GroupBlocks
                .Where(g => g.Status != GroupStatus.Cancelled && g.ReleasedAt == null && g.CutoffDate <= day)
                .ToListAsync(token);
            foreach (var g in toRelease) g.ReleasedAt = clock.GetUtcNow();

            t.BusinessDate = day.AddDays(1);
            db.NightAudits.Add(audit);
            db.Audit(tenant.TenantId, "night_audit", nameof(NightAuditEntity), audit.Id, new
            {
                businessDate = day,
                noShows = audit.NoShows,
                groupsReleased = toRelease.Select(g => g.Code),
                newBusinessDate = t.BusinessDate
            });
            await db.SaveChangesAsync(token);
        }, ct);

        return Map(audit);
    }

    public async Task<IReadOnlyList<NightAuditDto>> GetHistoryAsync(int take = 60, CancellationToken ct = default)
    {
        var rows = await db.NightAudits.OrderByDescending(n => n.BusinessDate).Take(Math.Clamp(take, 1, 366)).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    /// <summary>Figures of the closed day. Room revenue is the nightly share of each in-house stay.</summary>
    private async Task<NightAuditEntity> BuildFiguresAsync(Tenant t, DateOnly day, CancellationToken ct)
    {
        var roomsAvailable = await db.Rooms.CountAsync(r => r.Status != RoomStatus.OutOfService, ct);

        var stays = await db.Reservations
            .Where(r => r.CheckIn <= day && r.CheckOut >= day)
            .Select(r => new { r.Status, r.CheckIn, r.CheckOut, r.TotalAmount, r.MealPlanSupplement, r.Adults, r.Children, r.CancelledAt })
            .ToListAsync(ct);
        var inHouse = stays.Where(s => s.Status == ReservationStatus.CheckedIn && s.CheckIn <= day && s.CheckOut > day).ToList();
        var nights = (DateOnly ci, DateOnly co) => Math.Max(1, co.DayNumber - ci.DayNumber);
        var roomRevenue = decimal.Round(inHouse.Sum(s => s.TotalAmount / nights(s.CheckIn, s.CheckOut)), 2);
        var mealRevenue = decimal.Round(inHouse.Sum(s => Math.Max(1, s.Adults + s.Children) * s.MealPlanSupplement), 2);

        var since = new DateTimeOffset(day.AddDays(-2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var cancelledToday = await db.Reservations
            .Where(r => r.Status == ReservationStatus.Cancelled && r.CancelledAt != null && r.CancelledAt >= since)
            .Select(r => r.CancelledAt!.Value)
            .ToListAsync(ct);

        var charges = await db.Charges.Where(c => c.BusinessDate == day)
            .Select(c => new { c.Category, c.Total }).ToListAsync(ct);
        var payments = await db.Payments.Where(p => p.BusinessDate == day)
            .Select(p => new { p.Method, p.Type, p.Amount, p.StampDuty }).ToListAsync(ct);

        var occupied = inHouse.Count;
        var details = new
        {
            paymentsByMethod = payments.GroupBy(p => p.Method.ToString()).ToDictionary(g => g.Key,
                g => g.Sum(p => (p.Type == PaymentType.Refund ? -p.Amount : p.Amount) + p.StampDuty)),
            extrasByCategory = charges.GroupBy(c => c.Category.ToString()).ToDictionary(g => g.Key, g => g.Sum(c => c.Total))
        };

        return new NightAuditEntity
        {
            TenantId = tenant.TenantId,
            BusinessDate = day,
            CompletedAt = clock.GetUtcNow(),
            UserId = user.UserId,
            UserName = user.Email ?? "system",
            RoomsAvailable = roomsAvailable,
            RoomsOccupied = occupied,
            Arrivals = stays.Count(s => s.CheckIn == day && s.Status is ReservationStatus.CheckedIn or ReservationStatus.CheckedOut),
            Departures = stays.Count(s => s.CheckOut == day && s.Status == ReservationStatus.CheckedOut),
            NoShows = stays.Count(s => s.CheckIn <= day && s.Status == ReservationStatus.NoShow && s.CheckIn == day),
            Cancellations = cancelledToday.Count(c => DateOnly.FromDateTime(t.LocalNow(c)) == day),
            RoomRevenue = roomRevenue,
            MealPlanRevenue = mealRevenue,
            ExtrasRevenue = decimal.Round(charges.Sum(c => c.Total), 2),
            PaymentsTotal = decimal.Round(payments.Sum(p => (p.Type == PaymentType.Refund ? -p.Amount : p.Amount) + p.StampDuty), 2),
            OccupancyRate = roomsAvailable > 0 ? decimal.Round((decimal)occupied / roomsAvailable * 100m, 1) : 0m,
            AverageDailyRate = occupied > 0 ? decimal.Round(roomRevenue / occupied, 2) : 0m,
            RevPar = roomsAvailable > 0 ? decimal.Round(roomRevenue / roomsAvailable, 2) : 0m,
            Details = JsonSerializer.Serialize(details)
        };
    }

    private Task<List<Reservation>> PendingArrivalsAsync(DateOnly day, CancellationToken ct) =>
        db.Reservations.Include(r => r.Guest).Include(r => r.Room)
            .Where(r => r.Status == ReservationStatus.Confirmed && r.CheckIn <= day)
            .OrderBy(r => r.CheckIn).ToListAsync(ct);

    private Task<List<Reservation>> PendingDeparturesAsync(DateOnly day, CancellationToken ct) =>
        db.Reservations.Include(r => r.Guest).Include(r => r.Room)
            .Where(r => r.Status == ReservationStatus.CheckedIn && r.CheckOut <= day)
            .OrderBy(r => r.CheckOut).ToListAsync(ct);

    private async Task<Dictionary<Guid, decimal>> PaidAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var rows = await db.Payments.Where(p => ids.Contains(p.ReservationId))
            .Select(p => new { p.ReservationId, p.Amount, p.Type }).ToListAsync(ct);
        return rows.GroupBy(p => p.ReservationId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Type == PaymentType.Refund ? -p.Amount : p.Amount));
    }

    private static PendingStayDto Map(Reservation r, decimal paid) => new(
        r.Id, r.ConfirmationCode, r.Guest?.FullName ?? "", r.Room?.Number ?? "", r.CheckIn, r.CheckOut,
        r.Status, r.GuaranteeType, r.DepositRequired, paid, r.DepositDueDate);

    private static NightAuditDto Map(NightAuditEntity n) => new(
        n.Id, n.BusinessDate, n.CompletedAt, n.UserName, n.RoomsAvailable, n.RoomsOccupied, n.Arrivals,
        n.Departures, n.NoShows, n.Cancellations, n.RoomRevenue, n.MealPlanRevenue, n.ExtrasRevenue,
        n.PaymentsTotal, n.OccupancyRate, n.AverageDailyRate, n.RevPar,
        n.Details is null ? null : JsonSerializer.Deserialize<JsonElement>(n.Details));
}
