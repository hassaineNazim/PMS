using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Charges;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Billing;

public record PaymentLineDto(Guid Id, decimal Amount, PaymentMethod Method, PaymentType Type,
    decimal StampDuty, string? Reference, DateTimeOffset PaidAt, Guid? FolioId = null, DateOnly BusinessDate = default);

/// <summary>Money of one folio window (or of the whole stay).</summary>
public record FolioTotals(decimal Room, decimal Meal, decimal Extras, decimal Subtotal, decimal Tax,
    decimal Stamp, decimal Total, decimal Paid, decimal Balance);

/// <summary>One bill of the stay.</summary>
public record FolioWindowDto(
    Guid Id, int Number, string Name, FolioPayer Payer, Guid? CompanyAccountId, string? CompanyAccountName,
    bool CarriesStay, decimal RoomSubtotal, decimal MealPlanSubtotal, decimal ExtrasSubtotal, decimal Subtotal,
    decimal TaxAmount, decimal StampDuty, decimal Total, decimal AmountPaid, decimal BalanceDue,
    DateTimeOffset? TransferredToAccountAt, Guid? InvoiceId, string? InvoiceNumber,
    IReadOnlyList<ChargeDto> Charges, IReadOnlyList<PaymentLineDto> Payments);

/// <summary>The whole stay: totals of every folio together, plus each folio.</summary>
public record FolioDto(
    Guid ReservationId,
    string GuestName,
    string RoomNumber,
    MealPlan MealPlan,
    decimal RoomSubtotal,
    decimal MealPlanSubtotal,
    decimal ExtrasSubtotal,
    decimal Subtotal,
    decimal TaxRate,
    decimal TaxAmount,
    decimal StampDuty,
    decimal Total,
    decimal AmountPaid,
    decimal BalanceDue,
    string Currency,
    IReadOnlyList<ChargeDto> Charges,
    IReadOnlyList<PaymentLineDto> Payments,
    IReadOnlyList<FolioWindowDto> Folios,
    DateOnly BusinessDate);

public record CreateFolioRequest(string Name, FolioPayer Payer, Guid? CompanyAccountId, bool CarriesStay);
public record RouteStayRequest(Guid FolioId);
public record MoveChargeRequest(Guid FolioId);

public interface IFolioService
{
    Task<FolioDto> GetAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>The folios of a stay, creating the main folio when missing.</summary>
    Task<List<Folio>> EnsureFoliosAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>The given folio of the stay (checked), or its main folio when null.</summary>
    Task<Folio> ResolveFolioAsync(Guid reservationId, Guid? folioId, CancellationToken ct = default);

    Task<FolioDto> CreateFolioAsync(Guid reservationId, CreateFolioRequest request, CancellationToken ct = default);

    /// <summary>Routes the room and board amounts to another folio (e.g. paid by the company).</summary>
    Task<FolioDto> RouteStayAsync(Guid reservationId, Guid folioId, CancellationToken ct = default);

    Task<FolioDto> MoveChargeAsync(Guid chargeId, Guid folioId, CancellationToken ct = default);

    /// <summary>Deferred billing: the folio balance becomes a receivable of its company account.</summary>
    Task<FolioDto> TransferToAccountAsync(Guid folioId, CancellationToken ct = default);

    /// <summary>Issues an invoice for every folio of the stay that has none yet.</summary>
    Task IssueInvoicesAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>Recomputes and persists the invoices of a reservation (stay lines, extras, stamp, paid).</summary>
    Task RefreshInvoiceAsync(Guid reservationId, CancellationToken ct = default);
}

public class FolioService(IApplicationDbContext db, ICurrentTenant tenant) : IFolioService
{
    private const int MaxFolios = 8;

    public async Task<FolioDto> GetAsync(Guid reservationId, CancellationToken ct = default)
    {
        var res = await db.Reservations.Include(r => r.Guest).Include(r => r.Room)
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), reservationId);

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var folios = await EnsureFoliosAsync(reservationId, ct);
        var main = folios.First(f => f.IsMain);
        var charges = await db.Charges.Where(c => c.ReservationId == reservationId).OrderBy(c => c.PostedAt).ToListAsync(ct);
        var payments = await db.Payments.Where(p => p.ReservationId == reservationId).OrderBy(p => p.PaidAt).ToListAsync(ct);
        var invoices = await db.Invoices.Where(i => i.ReservationId == reservationId).ToListAsync(ct);
        var accountIds = folios.Where(f => f.CompanyAccountId != null).Select(f => f.CompanyAccountId!.Value).ToList();
        var accounts = await db.CompanyAccounts.Where(a => accountIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name, ct);

        var stayFolio = res.RoomFolioId ?? main.Id;
        var windows = folios.Select(f =>
        {
            var fc = charges.Where(c => (c.FolioId ?? main.Id) == f.Id).ToList();
            var fp = payments.Where(p => (p.FolioId ?? main.Id) == f.Id).ToList();
            var tot = Compute(res, t, f.Id == stayFolio, fc, fp);
            var inv = invoices.FirstOrDefault(i => (i.FolioId ?? main.Id) == f.Id);
            return new FolioWindowDto(
                f.Id, f.Number, f.Name, f.Payer, f.CompanyAccountId,
                f.CompanyAccountId is Guid a && accounts.TryGetValue(a, out var n) ? n : null,
                f.Id == stayFolio, tot.Room, tot.Meal, tot.Extras, tot.Subtotal, tot.Tax, tot.Stamp, tot.Total,
                tot.Paid, tot.Balance, f.TransferredToAccountAt, inv?.Id, inv?.Number,
                fc.Select(c => MapCharge(c, main.Id)).ToList(), fp.Select(p => MapPayment(p, main.Id)).ToList());
        }).ToList();

        var all = Compute(res, t, true, charges, payments);
        return new FolioDto(
            res.Id, res.Guest?.FullName ?? "", res.Room?.Number ?? "", res.MealPlan,
            all.Room, all.Meal, all.Extras, all.Subtotal, t.DefaultTaxRate, all.Tax, all.Stamp, all.Total, all.Paid, all.Balance,
            t.Currency,
            charges.Select(c => MapCharge(c, main.Id)).ToList(),
            payments.Select(p => MapPayment(p, main.Id)).ToList(),
            windows, t.BusinessDate);
    }

    public async Task<List<Folio>> EnsureFoliosAsync(Guid reservationId, CancellationToken ct = default)
    {
        var folios = await db.Folios.Where(f => f.ReservationId == reservationId).OrderBy(f => f.Number).ToListAsync(ct);
        if (folios.Count > 0) return folios;

        var main = new Folio { TenantId = tenant.TenantId, ReservationId = reservationId, Number = 1, Name = "Principal" };
        db.Folios.Add(main);
        await db.SaveChangesAsync(ct);
        return [main];
    }

    public async Task<Folio> ResolveFolioAsync(Guid reservationId, Guid? folioId, CancellationToken ct = default)
    {
        var folios = await EnsureFoliosAsync(reservationId, ct);
        if (folioId is null) return folios.First(f => f.IsMain);
        return folios.FirstOrDefault(f => f.Id == folioId)
            ?? throw new BusinessRuleException("This folio does not belong to the reservation.");
    }

    public async Task<FolioDto> CreateFolioAsync(Guid reservationId, CreateFolioRequest request, CancellationToken ct = default)
    {
        var res = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), reservationId);
        if (res.Status is not (ReservationStatus.Confirmed or ReservationStatus.CheckedIn))
            throw new BusinessRuleException($"Cannot add a folio to a {res.Status} reservation.");
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new BusinessRuleException("The folio needs a name.");

        if (request.Payer == FolioPayer.Account)
        {
            var account = await db.CompanyAccounts.FirstOrDefaultAsync(a => a.Id == request.CompanyAccountId, ct)
                ?? throw new BusinessRuleException("Choose the company or agency that pays this folio.");
            if (!account.IsActive) throw new BusinessRuleException($"Account {account.Name} is inactive.");
        }

        var folios = await EnsureFoliosAsync(reservationId, ct);
        if (folios.Count >= MaxFolios) throw new BusinessRuleException($"A stay can have at most {MaxFolios} folios.");

        var folio = new Folio
        {
            TenantId = tenant.TenantId,
            ReservationId = reservationId,
            Number = folios.Max(f => f.Number) + 1,
            Name = request.Name.Trim(),
            Payer = request.Payer,
            CompanyAccountId = request.Payer == FolioPayer.Account ? request.CompanyAccountId : null
        };
        db.Folios.Add(folio);
        if (request.CarriesStay) res.RoomFolioId = folio.Id;
        await db.SaveChangesAsync(ct);

        // After check-in every folio has its invoice.
        if (await db.Invoices.AnyAsync(i => i.ReservationId == reservationId, ct))
            await IssueInvoicesAsync(reservationId, ct);
        await RefreshInvoiceAsync(reservationId, ct);
        return await GetAsync(reservationId, ct);
    }

    public async Task<FolioDto> RouteStayAsync(Guid reservationId, Guid folioId, CancellationToken ct = default)
    {
        var res = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), reservationId);
        var folio = await ResolveFolioAsync(reservationId, folioId, ct);
        var current = await ResolveFolioAsync(reservationId, res.RoomFolioId, ct);
        if (current.TransferredToAccountAt != null || folio.TransferredToAccountAt != null)
            throw new BusinessRuleException("A folio already transferred to the receivables can no longer change.");

        res.RoomFolioId = folio.IsMain ? null : folio.Id;
        await db.SaveChangesAsync(ct);
        await RefreshInvoiceAsync(reservationId, ct);
        return await GetAsync(reservationId, ct);
    }

    public async Task<FolioDto> MoveChargeAsync(Guid chargeId, Guid folioId, CancellationToken ct = default)
    {
        var charge = await db.Charges.FirstOrDefaultAsync(c => c.Id == chargeId, ct)
            ?? throw new NotFoundException(nameof(Charge), chargeId);
        var source = await ResolveFolioAsync(charge.ReservationId, charge.FolioId, ct);
        var target = await ResolveFolioAsync(charge.ReservationId, folioId, ct);
        if (source.TransferredToAccountAt != null || target.TransferredToAccountAt != null)
            throw new BusinessRuleException("A folio already transferred to the receivables can no longer change.");

        charge.FolioId = target.Id;
        await db.SaveChangesAsync(ct);
        await RefreshInvoiceAsync(charge.ReservationId, ct);
        return await GetAsync(charge.ReservationId, ct);
    }

    public async Task<FolioDto> TransferToAccountAsync(Guid folioId, CancellationToken ct = default)
    {
        var folio = await db.Folios.FirstOrDefaultAsync(f => f.Id == folioId, ct)
            ?? throw new NotFoundException(nameof(Folio), folioId);
        if (folio.Payer != FolioPayer.Account || folio.CompanyAccountId is null)
            throw new BusinessRuleException("Only a folio paid by a company or agency account can be transferred.");
        if (folio.TransferredToAccountAt != null)
            throw new BusinessRuleException("This folio is already in the account's receivables.");

        var account = await db.CompanyAccounts.FirstAsync(a => a.Id == folio.CompanyAccountId, ct);
        if (!account.AllowDirectBilling)
            throw new BusinessRuleException($"Deferred billing is not allowed for {account.Name}.");

        await db.ExecuteInTransactionAsync(async token =>
        {
            await IssueInvoicesAsync(folio.ReservationId, token);
            await RefreshInvoiceAsync(folio.ReservationId, token);
            var main = await ResolveFolioAsync(folio.ReservationId, null, token);
            var invoice = await db.Invoices.FirstAsync(i => i.ReservationId == folio.ReservationId
                && (i.FolioId ?? main.Id) == folio.Id, token);

            if (account.CreditLimit > 0)
            {
                var open = await db.Invoices
                    .Where(i => i.CompanyAccountId == account.Id && i.DueDate != null && i.Id != invoice.Id
                                && i.Status != InvoiceStatus.Cancelled && i.BalanceDue > 0)
                    .SumAsync(i => i.BalanceDue, token);
                if (open + invoice.BalanceDue > account.CreditLimit)
                    throw new BusinessRuleException(
                        $"Credit limit of {account.Name} exceeded: open balance {open:N2} + {invoice.BalanceDue:N2} > {account.CreditLimit:N2}.");
            }

            var t = await db.TenantAsync(tenant.TenantId, token);
            folio.TransferredToAccountAt = DateTimeOffset.UtcNow;
            invoice.CompanyAccountId = account.Id;
            invoice.DueDate = t.BusinessDate.AddDays(account.PaymentTermsDays);
            db.Audit(tenant.TenantId, "folio_transferred_to_account", nameof(Folio), folio.Id,
                new { account = account.Name, invoice = invoice.Number, invoice.BalanceDue });
            await db.SaveChangesAsync(token);
        }, ct);

        return await GetAsync(folio.ReservationId, ct);
    }

    public async Task IssueInvoicesAsync(Guid reservationId, CancellationToken ct = default)
    {
        var res = await db.Reservations.Include(r => r.Room).FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), reservationId);
        var t = await db.TenantAsync(tenant.TenantId, ct);

        await db.ExecuteInTransactionAsync(async token =>
        {
            var folios = await EnsureFoliosAsync(reservationId, token);
            var main = folios.First(f => f.IsMain);
            var invoices = await db.Invoices.Where(i => i.ReservationId == reservationId).ToListAsync(token);
            foreach (var folio in folios)
            {
                if (invoices.Any(i => (i.FolioId ?? main.Id) == folio.Id)) continue;
                var invoice = new Invoice
                {
                    TenantId = res.TenantId,
                    Number = await InvoiceNumbering.NextAsync(db, res.TenantId, token),
                    ReservationId = res.Id,
                    GuestId = res.GuestId,
                    RoomId = res.RoomId,
                    FolioId = folio.Id,
                    CompanyAccountId = folio.Payer == FolioPayer.Account ? folio.CompanyAccountId : null,
                    CheckIn = res.CheckIn,
                    CheckOut = res.CheckOut,
                    Nights = res.Nights,
                    PricePerNight = res.Room?.PricePerNight ?? 0,
                    TaxRate = t.DefaultTaxRate,
                    Currency = t.Currency,
                    Status = InvoiceStatus.Pending
                };
                ApplyStay(invoice, res, folio.Id == (res.RoomFolioId ?? main.Id));
                invoice.Recalculate();
                db.Invoices.Add(invoice);
                invoices.Add(invoice);
                db.Audit(res.TenantId, "invoice_created", nameof(Invoice), invoice.Id,
                    new { invoice.Number, folio = folio.Name });
                // Saved one by one so the next number sees this one.
                await db.SaveChangesAsync(token);
            }
        }, ct);
    }

    public async Task RefreshInvoiceAsync(Guid reservationId, CancellationToken ct = default)
    {
        var invoices = await db.Invoices.Where(i => i.ReservationId == reservationId).ToListAsync(ct);
        if (invoices.Count == 0) return;

        var res = await db.Reservations.Include(r => r.Room).FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        if (res is null) return;
        var folios = await EnsureFoliosAsync(reservationId, ct);
        var main = folios.First(f => f.IsMain);
        var stayFolio = res.RoomFolioId ?? main.Id;

        var charges = await db.Charges.Where(c => c.ReservationId == reservationId).ToListAsync(ct);
        var payments = await db.Payments.Where(p => p.ReservationId == reservationId).ToListAsync(ct);

        foreach (var invoice in invoices)
        {
            // Invoices issued before multiple folios belong to the main folio.
            invoice.FolioId ??= main.Id;
            var folioId = invoice.FolioId.Value;

            // Keep the stay lines in sync with the reservation (dates, room, meal plan
            // may be edited after check-in).
            invoice.RoomId = res.RoomId;
            invoice.CheckIn = res.CheckIn;
            invoice.CheckOut = res.CheckOut;
            invoice.Nights = res.Nights;
            if (res.Room is not null) invoice.PricePerNight = res.Room.PricePerNight;
            ApplyStay(invoice, res, folioId == stayFolio);

            var fc = charges.Where(c => (c.FolioId ?? main.Id) == folioId).ToList();
            var fp = payments.Where(p => (p.FolioId ?? main.Id) == folioId).ToList();
            invoice.ExtrasSubtotal = decimal.Round(fc.Sum(c => c.Total), 2);
            invoice.StampDuty = decimal.Round(fp.Sum(p => p.StampDuty), 2);
            invoice.AmountPaid = decimal.Round(fp.Sum(p => p.SignedCollected), 2);
            invoice.Recalculate();

            // A cancelled or no-show booking with nothing left to bill or refund leaves an
            // empty invoice: cancel it (its number is kept) instead of leaving it open.
            if (res.Status is ReservationStatus.Cancelled or ReservationStatus.NoShow
                && invoice.Total == 0 && fp.Count == 0 && invoice.Status != InvoiceStatus.Cancelled)
                invoice.Status = InvoiceStatus.Cancelled;
        }
        await db.SaveChangesAsync(ct);
    }

    private static void ApplyStay(Invoice invoice, Reservation res, bool carriesStay)
    {
        invoice.IncludesStay = carriesStay && res.BillsStay;
        invoice.RoomSubtotal = invoice.IncludesStay ? res.TotalAmount : 0m;
        invoice.MealPlanSubtotal = invoice.IncludesStay ? res.MealPlanTotal : 0m;
    }

    /// <summary>Pure folio math for a whole stay that carries its room and board.</summary>
    public static FolioTotals Compute(Reservation res, Tenant t, List<Charge> charges, List<Payment> payments) =>
        Compute(res, t, true, charges, payments);

    /// <summary>
    /// Pure folio math shared by the read model and the invoices: room and board
    /// (only on the folio that carries the stay, and not for a cancelled/no-show
    /// booking) + extras + tax + cash stamp − payments.
    /// </summary>
    public static FolioTotals Compute(Reservation res, Tenant t, bool carriesStay, IEnumerable<Charge> charges, IEnumerable<Payment> payments)
    {
        var stay = carriesStay && res.BillsStay;
        var room = stay ? res.TotalAmount : 0m;
        var meal = stay ? res.MealPlanTotal : 0m;
        var payList = payments.ToList();
        var extras = decimal.Round(charges.Sum(c => c.Total), 2);
        var subtotal = decimal.Round(room + meal + extras, 2);
        var tax = decimal.Round(subtotal * t.DefaultTaxRate / 100m, 2);
        var stamp = decimal.Round(payList.Sum(p => p.StampDuty), 2);
        var total = decimal.Round(subtotal + tax + stamp, 2);
        // The stamp is part of the total AND collected on top of the cash payment
        // that triggered it, so paying the exact balance in cash settles the folio.
        var paid = decimal.Round(payList.Sum(p => p.SignedCollected), 2);
        var balance = decimal.Round(total - paid, 2);
        return new FolioTotals(room, meal, extras, subtotal, tax, stamp, total, paid, balance);
    }

    private static ChargeDto MapCharge(Charge c, Guid mainFolioId) =>
        new(c.Id, c.ReservationId, c.Category, c.Label, c.Quantity, c.UnitPrice, c.Total, c.PostedAt,
            c.FolioId ?? mainFolioId, c.BusinessDate);

    private static PaymentLineDto MapPayment(Payment p, Guid mainFolioId) =>
        new(p.Id, p.Amount, p.Method, p.Type, p.StampDuty, p.Reference, p.PaidAt, p.FolioId ?? mainFolioId, p.BusinessDate);
}

/// <summary>Sequential invoice numbers per tenant and year.</summary>
public static class InvoiceNumbering
{
    /// <summary>
    /// Next number, e.g. INV-2026-00042. Serialised per tenant (call inside a
    /// transaction); numbers are zero-padded, so the lexical maximum is the numeric one.
    /// </summary>
    public static async Task<string> NextAsync(IApplicationDbContext db, Guid tenantId, CancellationToken ct)
    {
        await db.LockInvoiceNumberingAsync(tenantId, ct);
        var prefix = $"INV-{DateTime.UtcNow.Year}-";
        var last = await db.Invoices
            .Where(i => i.Number.StartsWith(prefix))
            .OrderByDescending(i => i.Number)
            .Select(i => i.Number)
            .FirstOrDefaultAsync(ct);
        var next = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{next:D5}";
    }
}
