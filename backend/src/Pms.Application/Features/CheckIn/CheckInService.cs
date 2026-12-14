using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Application.Features.Billing;
using Pms.Application.Integrations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.CheckIn;

/// <summary>
/// Orchestrates the check-in flow atomically:
///   reservation -> CheckedIn, room -> Occupied, one invoice per folio, audit logged.
/// Check-out requires every folio to be settled; a folio paid by a company account
/// with deferred billing is transferred to its receivables instead.
/// The in-room display (IPTV) push is best-effort: a failure is logged to the
/// audit trail but never rolls back the check-in.
/// </summary>
public class CheckInService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    IDisplayProvider display,
    IFolioService folio,
    ILogger<CheckInService> logger) : ICheckInService
{
    public async Task<CheckInResult> CheckInAsync(Guid reservationId, CheckInRequest request, CancellationToken ct = default)
    {
        var reservation = await db.Reservations
            .Include(r => r.Guest)
            .Include(r => r.Room)
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), reservationId);

        if (reservation.Status == ReservationStatus.CheckedIn)
            throw new BusinessRuleException("Guest is already checked in.");
        if (reservation.Status != ReservationStatus.Confirmed)
            throw new BusinessRuleException($"Cannot check in a reservation with status {reservation.Status}.");

        var room = reservation.Room ?? throw new NotFoundException(nameof(Room), reservation.RoomId);
        if (room.Status == RoomStatus.Occupied)
            throw new ConflictException("The room is already occupied.");
        if (room.Status == RoomStatus.OutOfService)
            throw new ConflictException("The room is out of service.");
        if (room.Status == RoomStatus.Dirty)
            throw new BusinessRuleException("The room is marked as dirty and must be cleaned before check-in.");

        var tenantEntity = await db.TenantAsync(reservation.TenantId, ct);
        if (reservation.CheckIn > tenantEntity.BusinessDate)
            throw new BusinessRuleException(
                $"Arrival is planned on {reservation.CheckIn:yyyy-MM-dd}; the business day is {tenantEntity.BusinessDate:yyyy-MM-dd}. Change the arrival date for an early check-in.");

        Invoice invoice = null!;
        await db.ExecuteInTransactionAsync(async token =>
        {
            reservation.Status = ReservationStatus.CheckedIn;
            reservation.AccompanyingGuests = request.AccompanyingGuests;
            reservation.UpdatedAt = DateTimeOffset.UtcNow;
            room.Status = RoomStatus.Occupied;
            room.UpdatedAt = DateTimeOffset.UtcNow;

            db.Audit(tenant.TenantId, "check_in", "reservation", reservation.Id,
                new { guest = reservation.Guest?.FullName, room = room.Number });
            await db.SaveChangesAsync(token);

            await folio.IssueInvoicesAsync(reservation.Id, token);
            await folio.RefreshInvoiceAsync(reservation.Id, token);

            // The invoice returned is the one carrying the stay.
            var folios = await folio.EnsureFoliosAsync(reservation.Id, token);
            var stayFolio = reservation.RoomFolioId ?? folios.First(f => f.IsMain).Id;
            invoice = await db.Invoices.FirstAsync(i => i.ReservationId == reservation.Id && i.FolioId == stayFolio, token);
        }, ct);

        // Best-effort IPTV / signage push (outside the transaction).
        var displayResult = await TryNotifyDisplayAsync(reservation, room, tenantEntity, ct);

        return new CheckInResult(
            reservation.Id,
            reservation.Guest?.FullName ?? string.Empty,
            room.Number,
            reservation.CheckOut,
            invoice.Id,
            invoice.Number,
            invoice.Total,
            displayResult.Success,
            displayResult.Provider,
            displayResult.Error);
    }

    public async Task<CheckOutResult> CheckOutAsync(Guid reservationId, CancellationToken ct = default)
    {
        var reservation = await db.Reservations
            .Include(r => r.Guest)
            .Include(r => r.Room)
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), reservationId);

        if (reservation.Status != ReservationStatus.CheckedIn)
            throw new BusinessRuleException($"Cannot check out a reservation with status {reservation.Status}.");

        // Every folio must be settled; account folios go to the receivables.
        var bill = await folio.GetAsync(reservationId, ct);
        var unpaid = bill.Folios.Where(f => f.BalanceDue > 0 && f.TransferredToAccountAt == null).ToList();
        foreach (var window in unpaid.Where(f => f.Payer == FolioPayer.Account))
            await folio.TransferToAccountAsync(window.Id, ct);
        var guestDue = unpaid.Where(f => f.Payer == FolioPayer.Guest).ToList();
        if (guestDue.Count > 0)
            throw new BusinessRuleException("Outstanding balance: " + string.Join(", ",
                guestDue.Select(f => $"folio {f.Number} ({f.Name}) {f.BalanceDue:N2} {bill.Currency}")) +
                ". Settle it before check-out.");

        var room = reservation.Room!;
        await db.ExecuteInTransactionAsync(async token =>
        {
            reservation.Status = ReservationStatus.CheckedOut;
            reservation.UpdatedAt = DateTimeOffset.UtcNow;
            room.Status = RoomStatus.Dirty; // needs housekeeping before re-letting
            room.HousekeepingStatus = HousekeepingStatus.Dirty;
            room.UpdatedAt = DateTimeOffset.UtcNow;

            db.Audit(tenant.TenantId, "check_out", "reservation", reservation.Id,
                new { guest = reservation.Guest?.FullName, room = room.Number });
            await db.SaveChangesAsync(token);
        }, ct);

        var cleared = false;
        try
        {
            var result = await display.ClearAsync(room.Number, ct);
            cleared = result.Success;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Display clear failed for room {Room}", room.Number);
        }

        return new CheckOutResult(reservation.Id, reservation.Guest?.FullName ?? string.Empty, room.Number, cleared);
    }

    private async Task<DisplayResult> TryNotifyDisplayAsync(Reservation reservation, Room room, Tenant tenantEntity, CancellationToken ct)
    {
        try
        {
            var info = new GuestDisplayInfo(
                reservation.Guest?.FullName ?? string.Empty,
                room.Number,
                reservation.CheckOut,
                reservation.Guest?.Language ?? "en",
                tenantEntity.Name);
            var result = await display.ShowWelcomeAsync(info, ct);
            db.Audit(tenant.TenantId, "display_notification", "reservation", reservation.Id, result, result.Success,
                result.Success ? null : result.Error);
            await db.SaveChangesAsync(ct);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Display welcome push failed for reservation {Id}", reservation.Id);
            db.Audit(tenant.TenantId, "display_notification", "reservation", reservation.Id,
                new { error = ex.Message }, false, ex.Message);
            await db.SaveChangesAsync(ct);
            return DisplayResult.Fail(display.Name, ex.Message);
        }
    }
}
