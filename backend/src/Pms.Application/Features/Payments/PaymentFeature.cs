using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Billing;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Payments;

public record RecordPaymentRequest(Guid ReservationId, decimal Amount, PaymentMethod Method,
    PaymentType Type, string? Reference, string? Notes, Guid? FolioId = null);

public record PaymentResultDto(Guid Id, decimal Amount, PaymentMethod Method, PaymentType Type,
    decimal StampDuty, decimal NewBalanceDue);

public class RecordPaymentValidator : AbstractValidator<RecordPaymentRequest>
{
    public RecordPaymentValidator()
    {
        RuleFor(x => x.ReservationId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reference).MaximumLength(100)
            .Must(r => !HotelData.LooksLikeCardNumber(r))
            .WithMessage("Never record a full card number: keep only the last 4 digits or the terminal receipt number.");
    }
}

public interface IPaymentService
{
    Task<PaymentResultDto> RecordAsync(RecordPaymentRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public class PaymentService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    ICurrentUser user,
    IFolioService folio) : IPaymentService
{
    public async Task<PaymentResultDto> RecordAsync(RecordPaymentRequest request, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == request.ReservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), request.ReservationId);
        var target = await folio.ResolveFolioAsync(reservation.Id, request.FolioId, ct);

        var t = await db.TenantAsync(tenant.TenantId, ct);

        // Droit de timbre applies to cash receipts only (not refunds).
        decimal stamp = (request.Method == PaymentMethod.Cash && request.Type != PaymentType.Refund)
            ? t.ComputeFiscalStamp(request.Amount)
            : 0m;

        // Attach cash movements to the user's currently open cash session, if any.
        Guid? sessionId = null;
        if (request.Method == PaymentMethod.Cash)
        {
            var session = await db.CashSessions.FirstOrDefaultAsync(
                s => s.Status == CashSessionStatus.Open && s.UserId == user.UserId, ct);
            sessionId = session?.Id;
        }

        var main = await folio.ResolveFolioAsync(reservation.Id, null, ct);
        var payment = new Payment
        {
            TenantId = tenant.TenantId,
            ReservationId = reservation.Id,
            FolioId = target.Id,
            GuestId = reservation.GuestId,
            InvoiceId = await db.Invoices
                .Where(i => i.ReservationId == reservation.Id && (i.FolioId ?? main.Id) == target.Id)
                .Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct),
            Amount = request.Amount,
            Method = request.Method,
            Type = request.Type,
            StampDuty = stamp,
            Reference = request.Reference,
            Notes = request.Notes,
            CashSessionId = sessionId,
            UserId = user.UserId,
            BusinessDate = t.BusinessDate
        };
        await db.ExecuteInTransactionAsync(async token =>
        {
            db.Payments.Add(payment);
            await db.SaveChangesAsync(token);
            await folio.RefreshInvoiceAsync(reservation.Id, token);
        }, ct);

        var f = await folio.GetAsync(reservation.Id, ct);
        var balance = f.Folios.FirstOrDefault(w => w.Id == target.Id)?.BalanceDue ?? f.BalanceDue;

        return new PaymentResultDto(payment.Id, payment.Amount, payment.Method, payment.Type, stamp, balance);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException(nameof(Payment), id);

        var t = await db.TenantAsync(tenant.TenantId, ct);
        if (payment.BusinessDate < t.BusinessDate)
            throw new BusinessRuleException(
                $"This payment belongs to the closed business day {payment.BusinessDate:yyyy-MM-dd}: record a refund instead.");
        if (payment.CashSessionId is Guid sid &&
            await db.CashSessions.AnyAsync(s => s.Id == sid && s.Status == CashSessionStatus.Closed, ct))
            throw new BusinessRuleException("This cash payment belongs to a closed cash session: record a refund instead.");

        var reservationId = payment.ReservationId;
        await db.ExecuteInTransactionAsync(async token =>
        {
            db.Payments.Remove(payment);
            await db.SaveChangesAsync(token);
            await folio.RefreshInvoiceAsync(reservationId, token);
        }, ct);
    }
}
