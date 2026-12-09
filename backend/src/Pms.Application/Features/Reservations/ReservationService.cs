using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Billing;
using Pms.Application.Features.Inventory;
using Pms.Application.Features.Pricing;
using Pms.Application.Security;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Reservations;

public class ReservationService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    IPricingService pricing,
    IFolioService folio,
    IInventoryService? inventory = null,
    IPermissionService? permissions = null,
    TimeProvider? clock = null) : IReservationService
{
    private readonly IInventoryService _inventory = inventory ?? new InventoryService(db);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // ------------------------------------------------------------------ queries

    private IQueryable<Reservation> Query() => db.Reservations
        .Include(r => r.Guest).Include(r => r.Room).Include(r => r.RatePlan)
        .Include(r => r.CompanyAccount).Include(r => r.AgencyAccount)
        .Include(r => r.GroupBlock).Include(r => r.Channel);

    public async Task<IReadOnlyList<ReservationDto>> GetAllAsync(DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var query = Query();
        if (from.HasValue) query = query.Where(r => r.CheckOut > from.Value);
        if (to.HasValue) query = query.Where(r => r.CheckIn < to.Value);

        var list = await query.OrderBy(r => r.CheckIn).ToListAsync(ct);
        var paid = await PaidByReservationAsync(list.Select(r => r.Id).ToList(), ct);
        return list.Select(r => Map(r, paid.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<ReservationDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var res = await Query().FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(Reservation), id);
        var paid = await PaidByReservationAsync([id], ct);
        return Map(res, paid.GetValueOrDefault(id));
    }

    public async Task<IReadOnlyList<AvailableRoomDto>> GetAvailableRoomsAsync(AvailabilityRequest request, CancellationToken ct = default)
    {
        if (request.CheckOut <= request.CheckIn)
            throw new BusinessRuleException("Check-out must be after check-in.");

        var nights = request.CheckOut.DayNumber - request.CheckIn.DayNumber;
        var plan = request.RatePlanId is Guid pid
            ? await db.RatePlans.FirstOrDefaultAsync(p => p.Id == pid, ct) ?? throw new NotFoundException(nameof(RatePlan), pid)
            : null;
        var t = await db.TenantAsync(tenant.TenantId, ct);

        var query = db.Rooms.Where(r => r.Status != RoomStatus.OutOfService);
        if (request.Type.HasValue) query = query.Where(r => r.Type == request.Type.Value);

        // A room is free when it has no blocking reservation overlapping [CheckIn, CheckOut).
        var rooms = await query.Where(r => !db.Reservations.Any(res =>
                res.RoomId == r.Id &&
                Reservation.BlockingStatuses.Contains(res.Status) &&
                res.CheckIn < request.CheckOut &&
                res.CheckOut > request.CheckIn))
            .OrderBy(r => r.Number)
            .ToListAsync(ct);

        var restrictions = await LoadRestrictionsAsync(request.CheckIn, request.CheckOut, ct);
        var sellable = new Dictionary<RoomType, bool>();
        var result = new List<AvailableRoomDto>();
        foreach (var room in rooms)
        {
            if (!sellable.TryGetValue(room.Type, out var ok))
            {
                try
                {
                    await _inventory.EnsureSellableAsync(room.Type, request.CheckIn, request.CheckOut, request.GroupBlockId, null, ct);
                    ok = true;
                }
                catch (ConflictException) { ok = false; }
                sellable[room.Type] = ok;
            }
            if (!ok) continue; // the free rooms of this type are held for groups

            var rates = await pricing.GetNightlyRatesAsync(room.Type, room.PricePerNight, request.CheckIn, request.CheckOut, plan, ct);
            var violations = BookingRules.Check(plan, room.Type, request.CheckIn, request.CheckOut, t.BusinessDate, restrictions);
            result.Add(new AvailableRoomDto(room.Id, room.Number, room.Type, room.Capacity,
                rates.Count > 0 ? rates[0] : room.PricePerNight, nights, decimal.Round(rates.Sum(), 2),
                violations.Select(v => v.Message).ToList()));
        }
        return result;
    }

    // ------------------------------------------------------------------ create

    public async Task<ReservationDto> CreateAsync(CreateReservationRequest request, CancellationToken ct = default)
    {
        var reservation = await CreateFromDraftAsync(new ReservationDraft(
            request.GuestId, request.RoomId, request.CheckIn, request.CheckOut, request.Adults, request.Children,
            request.MealPlan, request.Notes, request.Source, request.RatePlanId, request.CompanyAccountId,
            request.AgencyAccountId, request.GuaranteeType, request.GuaranteeReference, request.GroupBlockId,
            OverrideRestrictions: request.OverrideRestrictions), ct);
        return await GetByIdAsync(reservation.Id, ct);
    }

    public async Task<Reservation> CreateFromDraftAsync(ReservationDraft d, CancellationToken ct = default)
    {
        if (d.CheckOut <= d.CheckIn)
            throw new BusinessRuleException("Check-out must be after check-in.");
        if (HotelData.LooksLikeCardNumber(d.GuaranteeReference))
            throw new BusinessRuleException(GuaranteeRules.NoCardNumber);

        var guest = await db.Guests.FirstOrDefaultAsync(g => g.Id == d.GuestId, ct)
            ?? throw new NotFoundException(nameof(Guest), d.GuestId);
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == d.RoomId, ct)
            ?? throw new NotFoundException(nameof(Room), d.RoomId);
        if (room.Status == RoomStatus.OutOfService)
            throw new BusinessRuleException($"Room {room.Number} is out of service.");

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var plan = await LoadPlanAsync(d.RatePlanId, d.CompanyAccountId, ct);
        await ValidateAccountsAsync(d.CompanyAccountId, d.AgencyAccountId, ct);

        GroupBlock? group = null;
        if (d.GroupBlockId is Guid gid)
        {
            group = await db.GroupBlocks.FirstOrDefaultAsync(g => g.Id == gid, ct)
                ?? throw new NotFoundException(nameof(GroupBlock), gid);
            if (group.Status == GroupStatus.Cancelled)
                throw new BusinessRuleException($"Group {group.Name} is cancelled.");
            if (d.CheckIn < group.ArrivalDate || d.CheckOut > group.DepartureDate)
                throw new BusinessRuleException($"The stay is outside the dates of group {group.Name}.");
        }

        if (d.EnforceConditions)
        {
            if (plan is { RequiresGuarantee: true } && d.GuaranteeType == GuaranteeType.None)
                throw new BusinessRuleException($"Rate plan {plan.Code} requires a guarantee (card, deposit, company…).");
            await CheckRestrictionsAsync(plan, room.Type, d.CheckIn, d.CheckOut, t, d.OverrideRestrictions, ct);
        }

        var reservation = new Reservation
        {
            TenantId = tenant.TenantId,
            GuestId = d.GuestId,
            RoomId = d.RoomId,
            CheckIn = d.CheckIn,
            CheckOut = d.CheckOut,
            Status = ReservationStatus.Confirmed,
            Adults = d.Adults,
            Children = d.Children,
            Notes = d.Notes,
            Source = d.Source,
            RatePlanId = plan?.Id,
            CompanyAccountId = d.CompanyAccountId,
            AgencyAccountId = d.AgencyAccountId,
            GroupBlockId = d.GroupBlockId,
            ChannelId = d.ChannelId,
            ExternalReference = d.ExternalReference,
            GuaranteeType = d.GuaranteeType,
            GuaranteeReference = d.GuaranteeReference?.Trim(),
            ConfirmationCode = await NewConfirmationCodeAsync(ct)
        };
        await ApplyPricingAsync(reservation, room, plan, t, d.MealPlan, d.NegotiatedRate, repriceMeal: true, ct);
        ApplyConditions(reservation, plan, t);

        await db.ExecuteInTransactionAsync(async token =>
        {
            // Serialise inventory decisions so two bookings can't take the last room of a type.
            await db.LockAsync($"inventory:{tenant.TenantId}", token);
            await EnsureNoOverlapAsync(room.Id, d.CheckIn, d.CheckOut, null, token);
            await _inventory.EnsureSellableAsync(room.Type, d.CheckIn, d.CheckOut, d.GroupBlockId, null, token);

            db.Reservations.Add(reservation);
            db.Folios.Add(new Folio
            {
                TenantId = tenant.TenantId, ReservationId = reservation.Id, Number = 1, Name = "Principal"
            });
            if (group is { RoomsBilledToAccount: true, CompanyAccountId: Guid accountId })
            {
                var groupFolio = new Folio
                {
                    TenantId = tenant.TenantId, ReservationId = reservation.Id, Number = 2,
                    Name = $"Groupe {group.Code}", Payer = FolioPayer.Account, CompanyAccountId = accountId
                };
                db.Folios.Add(groupFolio);
                reservation.RoomFolioId = groupFolio.Id;
            }
            // The PostgreSQL EXCLUDE constraint still guarantees no double-booking if
            // two requests pass the checks above; SaveChanges maps it to a ConflictException.
            await db.SaveChangesAsync(token);
        }, ct);

        reservation.Guest = guest;
        reservation.Room = room;
        return reservation;
    }

    // ------------------------------------------------------------------ update

    public async Task<ReservationDto> UpdateAsync(Guid id, UpdateReservationRequest request, CancellationToken ct = default)
    {
        var res = await db.Reservations.Include(r => r.Room).FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(Reservation), id);
        if (res.Status is ReservationStatus.CheckedOut or ReservationStatus.Cancelled or ReservationStatus.NoShow)
            throw new BusinessRuleException($"Cannot edit a {res.Status} reservation.");
        if (request.CheckOut <= request.CheckIn)
            throw new BusinessRuleException("Check-out must be after check-in.");
        if (HotelData.LooksLikeCardNumber(request.GuaranteeReference))
            throw new BusinessRuleException(GuaranteeRules.NoCardNumber);

        _ = await db.Guests.FirstOrDefaultAsync(g => g.Id == request.GuestId, ct)
            ?? throw new NotFoundException(nameof(Guest), request.GuestId);
        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == request.RoomId, ct)
            ?? throw new NotFoundException(nameof(Room), request.RoomId);

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var plan = await LoadPlanAsync(request.RatePlanId, request.CompanyAccountId, ct);
        await ValidateAccountsAsync(request.CompanyAccountId, request.AgencyAccountId, ct);

        var datesChanged = res.CheckIn != request.CheckIn || res.CheckOut != request.CheckOut;
        var typeChanged = res.Room?.Type != room.Type;
        var planChanged = res.RatePlanId != plan?.Id;

        // Conditions of sale apply to bookings not yet in house.
        if (res.Status == ReservationStatus.Confirmed && (datesChanged || typeChanged || planChanged))
            await CheckRestrictionsAsync(plan, room.Type, request.CheckIn, request.CheckOut, t, request.OverrideRestrictions, ct);

        await db.ExecuteInTransactionAsync(async token =>
        {
            await db.LockAsync($"inventory:{tenant.TenantId}", token);
            await EnsureNoOverlapAsync(request.RoomId, request.CheckIn, request.CheckOut, id, token);
            if (datesChanged || typeChanged)
                await _inventory.EnsureSellableAsync(room.Type, request.CheckIn, request.CheckOut, res.GroupBlockId, id, token);

            // Room move during an in-house stay: the old room is released (to be cleaned)
            // and the new one becomes occupied, so room statuses stay truthful.
            var roomChanged = res.RoomId != request.RoomId;
            if (roomChanged && res.Status == ReservationStatus.CheckedIn)
            {
                if (room.Status is RoomStatus.Occupied or RoomStatus.OutOfService)
                    throw new ConflictException($"Room {room.Number} is not available for a move ({room.Status}).");

                var oldRoom = await db.Rooms.FirstOrDefaultAsync(r => r.Id == res.RoomId, token);
                if (oldRoom is not null)
                {
                    oldRoom.Status = RoomStatus.Dirty;
                    oldRoom.UpdatedAt = DateTimeOffset.UtcNow;
                }
                room.Status = RoomStatus.Occupied;
                room.UpdatedAt = DateTimeOffset.UtcNow;
            }

            // The meal supplement is a price snapshot taken at booking: only re-price it
            // when the board type (or whether the plan includes it) actually changes.
            var newBoard = plan?.IncludedMealPlan ?? request.MealPlan;
            var repriceMeal = res.MealPlan != newBoard || (planChanged && (plan?.IncludedMealPlan != null || res.MealPlanSupplement == 0));

            res.GuestId = request.GuestId;
            res.RoomId = request.RoomId;
            res.Room = room;
            res.CheckIn = request.CheckIn;
            res.CheckOut = request.CheckOut;
            res.Adults = request.Adults;
            res.Children = request.Children;
            res.Notes = request.Notes;
            res.RatePlanId = plan?.Id;
            res.CompanyAccountId = request.CompanyAccountId;
            res.AgencyAccountId = request.AgencyAccountId;
            res.GuaranteeType = request.GuaranteeType;
            res.GuaranteeReference = request.GuaranteeReference?.Trim();
            await ApplyPricingAsync(res, room, plan, t, request.MealPlan, res.NegotiatedRate, repriceMeal, token);
            if (planChanged || datesChanged) ApplyConditions(res, plan, t);
            res.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(token);
        }, ct);

        // Re-sync the invoices issued at check-in (no-op before check-in).
        await folio.RefreshInvoiceAsync(id, ct);
        return await GetByIdAsync(id, ct);
    }

    // ------------------------------------------------------------------ cancellation & no-show

    public async Task<CancellationQuoteDto> GetCancellationQuoteAsync(Guid id, CancellationToken ct = default)
    {
        var res = await db.Reservations.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(Reservation), id);
        var t = await db.TenantAsync(tenant.TenantId, ct);
        return await QuoteAsync(res, t, ct);
    }

    public async Task<ReservationDto> CancelAsync(Guid id, CancelReservationRequest? request = null, CancellationToken ct = default)
    {
        var res = await db.Reservations.Include(r => r.Room).FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(Reservation), id);
        switch (res.Status)
        {
            case ReservationStatus.Cancelled: throw new BusinessRuleException("This reservation is already cancelled.");
            case ReservationStatus.CheckedOut: throw new BusinessRuleException("Cannot cancel a checked-out reservation.");
            case ReservationStatus.NoShow: throw new BusinessRuleException("Cannot cancel a no-show reservation.");
            case ReservationStatus.CheckedIn: throw new BusinessRuleException("The guest is in house: check them out instead.");
        }

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var quote = await QuoteAsync(res, t, ct);
        var waive = request?.WaiveFee ?? false;
        if (waive && quote.Fee > 0) await EnsureAsync(Permissions.ReservationsWaiveFees, ct);
        var fee = waive ? 0m : quote.Fee;

        await CloseWithFeeAsync(res, t, ReservationStatus.Cancelled, fee, ChargeCategory.CancellationFee,
            "Frais d'annulation", request?.Reason?.Trim(), ct);
        db.Audit(tenant.TenantId, "reservation_cancelled", nameof(Reservation), res.Id,
            new { fee, waived = waive && quote.Fee > 0, quote.NonRefundable, reason = request?.Reason });
        await db.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    public async Task<ReservationDto> MarkNoShowAsync(Guid id, NoShowRequest? request = null, CancellationToken ct = default)
    {
        var waive = request?.WaiveFee ?? false;
        if (waive) await EnsureAsync(Permissions.ReservationsWaiveFees, ct);
        await NoShowCoreAsync(id, waive, ct);
        return await GetByIdAsync(id, ct);
    }

    public Task MarkNoShowBySystemAsync(Guid id, CancellationToken ct = default) => NoShowCoreAsync(id, false, ct);

    private async Task NoShowCoreAsync(Guid id, bool waive, CancellationToken ct)
    {
        var res = await db.Reservations.Include(r => r.Room).FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NotFoundException(nameof(Reservation), id);
        if (res.Status != ReservationStatus.Confirmed)
            throw new BusinessRuleException($"Only an expected arrival can be marked as no-show (status {res.Status}).");

        var t = await db.TenantAsync(tenant.TenantId, ct);
        if (res.CheckIn > t.BusinessDate)
            throw new BusinessRuleException($"The arrival date {res.CheckIn:yyyy-MM-dd} is not reached yet.");

        // A no-show fee can only be collected on a guaranteed booking.
        var paid = (await PaidByReservationAsync([id], ct)).GetValueOrDefault(id);
        var guaranteed = res.GuaranteeType != GuaranteeType.None || paid > 0;
        var fee = waive || !guaranteed ? 0m : StayAmount.Compute(res.NoShowPenalty, res.NoShowPenaltyPercent, res.StayTotal, res.Nights);

        await CloseWithFeeAsync(res, t, ReservationStatus.NoShow, fee, ChargeCategory.NoShowFee, "Non-présentation (no-show)", null, ct);
        db.Audit(tenant.TenantId, "reservation_no_show", nameof(Reservation), res.Id, new { fee, guaranteed, waived = waive });
        await db.SaveChangesAsync(ct);
    }

    private async Task<CancellationQuoteDto> QuoteAsync(Reservation res, Tenant t, CancellationToken ct)
    {
        var paid = (await PaidByReservationAsync([res.Id], ct)).GetValueOrDefault(res.Id);
        if (res.CancellationPenalty == StayAmountRule.None)
            return new CancellationQuoteDto(0m, res.NonRefundable, true, null, res.CancellationPenalty, paid, t.Currency);

        var nowLocal = t.LocalNow(_clock.GetUtcNow());
        DateTime? freeUntil = res.NonRefundable
            ? null
            : res.CheckIn.ToDateTime(t.CheckInTime).AddHours(-res.CancellationDeadlineHours);
        var within = !res.NonRefundable && nowLocal <= freeUntil;
        var fee = within ? 0m : StayAmount.Compute(res.CancellationPenalty, res.CancellationPenaltyPercent, res.StayTotal, res.Nights);
        return new CancellationQuoteDto(fee, res.NonRefundable, within, freeUntil, res.CancellationPenalty, paid, t.Currency);
    }

    /// <summary>Closes the booking, posts the fee on its main folio and invoices what is owed or paid.</summary>
    private async Task CloseWithFeeAsync(Reservation res, Tenant t, ReservationStatus status, decimal fee,
        ChargeCategory category, string label, string? reason, CancellationToken ct)
    {
        await db.ExecuteInTransactionAsync(async token =>
        {
            res.Status = status;
            res.CancellationFee = fee;
            if (status == ReservationStatus.Cancelled)
            {
                res.CancelledAt = _clock.GetUtcNow();
                res.CancellationReason = reason;
            }
            res.UpdatedAt = DateTimeOffset.UtcNow;

            if (fee > 0)
            {
                var main = await folio.ResolveFolioAsync(res.Id, null, token);
                var charge = new Charge
                {
                    TenantId = tenant.TenantId,
                    ReservationId = res.Id,
                    FolioId = main.Id,
                    Category = category,
                    Label = label,
                    Quantity = 1,
                    UnitPrice = fee,
                    BusinessDate = t.BusinessDate
                };
                charge.Recalculate();
                db.Charges.Add(charge);
            }
            await db.SaveChangesAsync(token);

            if (fee > 0 || await db.Payments.AnyAsync(p => p.ReservationId == res.Id, token))
                await folio.IssueInvoicesAsync(res.Id, token);
            await folio.RefreshInvoiceAsync(res.Id, token);
        }, ct);
    }

    // ------------------------------------------------------------------ helpers

    private async Task<RatePlan?> LoadPlanAsync(Guid? planId, Guid? companyId, CancellationToken ct)
    {
        if (planId is not Guid pid) return null;
        var plan = await db.RatePlans.FirstOrDefaultAsync(p => p.Id == pid, ct)
            ?? throw new NotFoundException(nameof(RatePlan), pid);
        if (plan.CompanyAccountId is Guid reserved && reserved != companyId)
            throw new BusinessRuleException($"Rate plan {plan.Code} is reserved to another company account.");
        return plan;
    }

    private async Task ValidateAccountsAsync(Guid? companyId, Guid? agencyId, CancellationToken ct)
    {
        if (companyId is Guid c && !await db.CompanyAccounts.AnyAsync(a => a.Id == c && a.IsActive, ct))
            throw new BusinessRuleException("Unknown or inactive company account.");
        if (agencyId is Guid g && !await db.CompanyAccounts.AnyAsync(a => a.Id == g && a.IsActive && a.Type != AccountType.Company, ct))
            throw new BusinessRuleException("Unknown or inactive agency.");
    }

    private async Task<List<RateRestriction>> LoadRestrictionsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.RateRestrictions.Where(r => r.Date >= from && r.Date <= to).ToListAsync(ct);

    private async Task CheckRestrictionsAsync(RatePlan? plan, RoomType type, DateOnly checkIn, DateOnly checkOut,
        Tenant t, bool overrideRequested, CancellationToken ct)
    {
        var violations = BookingRules.Check(plan, type, checkIn, checkOut, t.BusinessDate,
            await LoadRestrictionsAsync(checkIn, checkOut, ct));
        if (violations.Count == 0) return;

        if (overrideRequested && await CanAsync(Permissions.RatesOverride, ct))
        {
            db.Audit(tenant.TenantId, "restrictions_overridden", nameof(Reservation), null,
                new { checkIn, checkOut, roomType = type.ToString(), rules = violations.Select(v => v.Code) });
            return;
        }
        var message = string.Join(" ", violations.Select(v => v.Message));
        throw new BusinessRuleException(overrideRequested ? message + " You are not allowed to override these conditions." : message);
    }

    private async Task ApplyPricingAsync(Reservation r, Room room, RatePlan? plan, Tenant t, MealPlan requestedBoard,
        decimal? negotiatedRate, bool repriceMeal, CancellationToken ct)
    {
        var board = plan?.IncludedMealPlan ?? requestedBoard;
        if (repriceMeal || r.MealPlan != board)
            r.MealPlanSupplement = plan?.IncludedMealPlan != null ? 0m : t.MealSupplement(board);
        r.MealPlan = board;
        r.NegotiatedRate = negotiatedRate;
        r.TotalAmount = negotiatedRate is decimal rate
            ? decimal.Round(rate * r.Nights, 2)
            : await pricing.ComputeRoomTotalAsync(room, r.CheckIn, r.CheckOut, plan, ct);
    }

    /// <summary>Snapshots the plan's conditions (they must not change after booking) and the deposit due.</summary>
    private static void ApplyConditions(Reservation r, RatePlan? plan, Tenant t)
    {
        r.NonRefundable = plan?.Kind == RatePlanKind.NonRefundable;
        r.CancellationDeadlineHours = plan?.CancellationDeadlineHours ?? 0;
        r.CancellationPenalty = plan?.CancellationPenalty ?? StayAmountRule.None;
        r.CancellationPenaltyPercent = plan?.CancellationPenaltyPercent ?? 0m;
        r.NoShowPenalty = plan?.NoShowPenalty ?? StayAmountRule.None;
        r.NoShowPenaltyPercent = plan?.NoShowPenaltyPercent ?? 0m;

        if (plan is { DepositRule: not StayAmountRule.None })
        {
            r.DepositRequired = StayAmount.Compute(plan.DepositRule, plan.DepositPercent, r.StayTotal, r.Nights);
            var due = t.BusinessDate.AddDays(plan.DepositDueDays);
            r.DepositDueDate = due > r.CheckIn ? r.CheckIn : due;
        }
        else
        {
            r.DepositRequired = 0m;
            r.DepositDueDate = null;
        }
    }

    private async Task<string> NewConfirmationCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = "R" + HotelData.RandomCode(7);
            if (!await db.Reservations.AnyAsync(r => r.ConfirmationCode == code, ct)) return code;
        }
        throw new ConflictException("Could not allocate a confirmation code, try again.");
    }

    private async Task EnsureNoOverlapAsync(Guid roomId, DateOnly checkIn, DateOnly checkOut, Guid? excludeId, CancellationToken ct)
    {
        var overlaps = await db.Reservations.AnyAsync(r =>
            r.RoomId == roomId &&
            (excludeId == null || r.Id != excludeId) &&
            Reservation.BlockingStatuses.Contains(r.Status) &&
            r.CheckIn < checkOut &&
            r.CheckOut > checkIn, ct);
        if (overlaps)
            throw new ConflictException("The room is already booked for the selected dates.");
    }

    /// <summary>Net amount received per reservation (payments − refunds, without the stamp).</summary>
    private async Task<Dictionary<Guid, decimal>> PaidByReservationAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var rows = await db.Payments.Where(p => ids.Contains(p.ReservationId))
            .Select(p => new { p.ReservationId, p.Amount, p.Type }).ToListAsync(ct);
        return rows.GroupBy(p => p.ReservationId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Type == PaymentType.Refund ? -p.Amount : p.Amount));
    }

    private Task<bool> CanAsync(string permission, CancellationToken ct) =>
        permissions is null ? Task.FromResult(true) : permissions.CurrentUserHasAsync(permission, ct);

    private async Task EnsureAsync(string permission, CancellationToken ct)
    {
        if (!await CanAsync(permission, ct)) throw new ForbiddenException($"Missing permission: {permission}.");
    }

    private static ReservationDto Map(Reservation r, decimal paid) => new(
        r.Id, r.GuestId, r.Guest?.FullName ?? string.Empty,
        r.RoomId, r.Room?.Number ?? string.Empty, r.Room?.Type ?? RoomType.Single,
        r.CheckIn, r.CheckOut, r.Nights, r.Status, r.Adults, r.Children,
        r.MealPlan, r.MealPlanTotal, r.TotalAmount, r.TotalAmount + r.MealPlanTotal,
        r.Notes, r.AccompanyingGuests,
        r.ConfirmationCode, r.Source, r.RatePlanId, r.RatePlan?.Name, r.NegotiatedRate,
        r.CompanyAccountId, r.CompanyAccount?.Name, r.AgencyAccountId, r.AgencyAccount?.Name,
        r.GroupBlockId, r.GroupBlock?.Name, r.Channel?.Name, r.ExternalReference,
        r.GuaranteeType, r.GuaranteeReference, r.DepositRequired, paid, r.DepositDueDate,
        r.NonRefundable, r.CancellationDeadlineHours, r.CancellationPenalty, r.NoShowPenalty,
        r.CancellationFee, r.CancellationReason, r.CancelledAt);
}
