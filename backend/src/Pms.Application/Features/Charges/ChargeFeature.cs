using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Billing;
using Pms.Application.Security;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Charges;

public record ChargeDto(Guid Id, Guid ReservationId, ChargeCategory Category, string Label,
    int Quantity, decimal UnitPrice, decimal Total, DateTimeOffset PostedAt,
    Guid? FolioId = null, DateOnly BusinessDate = default);

public record CreateChargeRequest(Guid ReservationId, ChargeCategory Category, string Label,
    int Quantity, decimal UnitPrice, Guid? FolioId = null);

public class CreateChargeValidator : AbstractValidator<CreateChargeRequest>
{
    public CreateChargeValidator()
    {
        RuleFor(x => x.ReservationId).NotEmpty();
        RuleFor(x => x.Label).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Quantity).GreaterThan(0);
        // Only a correction may be negative.
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).When(x => x.Category != ChargeCategory.Adjustment);
        RuleFor(x => x.Category).NotEqual(ChargeCategory.CancellationFee).NotEqual(ChargeCategory.NoShowFee)
            .WithMessage("Cancellation and no-show fees are posted by the cancellation / no-show actions.");
    }
}

public interface IChargeService
{
    Task<IReadOnlyList<ChargeDto>> GetForReservationAsync(Guid reservationId, CancellationToken ct = default);
    Task<ChargeDto> CreateAsync(CreateChargeRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public class ChargeService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    ICurrentUser user,
    IFolioService folio,
    IPermissionService permissions) : IChargeService
{
    public async Task<IReadOnlyList<ChargeDto>> GetForReservationAsync(Guid reservationId, CancellationToken ct = default) =>
        await db.Charges.Where(c => c.ReservationId == reservationId)
            .OrderBy(c => c.PostedAt).Select(c => Map(c)).ToListAsync(ct);

    public async Task<ChargeDto> CreateAsync(CreateChargeRequest request, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == request.ReservationId, ct)
            ?? throw new NotFoundException(nameof(Reservation), request.ReservationId);
        if (reservation.Status is ReservationStatus.CheckedOut or ReservationStatus.Cancelled or ReservationStatus.NoShow)
            throw new BusinessRuleException("Cannot post charges to a closed reservation.");
        if (request.Category == ChargeCategory.Adjustment)
            await permissions.EnsureAsync(Permissions.ChargesVoid, ct);

        var target = await folio.ResolveFolioAsync(reservation.Id, request.FolioId, ct);
        if (target.TransferredToAccountAt != null)
            throw new BusinessRuleException("This folio was transferred to the receivables; post on another folio.");

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var charge = new Charge
        {
            TenantId = tenant.TenantId,
            ReservationId = request.ReservationId,
            FolioId = target.Id,
            Category = request.Category,
            Label = request.Label.Trim(),
            Quantity = request.Quantity,
            UnitPrice = request.UnitPrice,
            CreatedByUserId = user.UserId,
            BusinessDate = t.BusinessDate
        };
        charge.Recalculate();
        db.Charges.Add(charge);
        await db.SaveChangesAsync(ct);
        await folio.RefreshInvoiceAsync(reservation.Id, ct);
        return Map(charge);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var charge = await db.Charges.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException(nameof(Charge), id);

        var t = await db.TenantAsync(tenant.TenantId, ct);
        if (charge.BusinessDate < t.BusinessDate)
            throw new BusinessRuleException(
                $"This charge belongs to the closed business day {charge.BusinessDate:yyyy-MM-dd}: post a correction instead.");
        // Removing a fee waives it: same right as waiving it at cancellation.
        await permissions.EnsureAsync(
            charge.Category is ChargeCategory.CancellationFee or ChargeCategory.NoShowFee
                ? Permissions.ReservationsWaiveFees
                : Permissions.ChargesVoid, ct);

        var folioRow = await folio.ResolveFolioAsync(charge.ReservationId, charge.FolioId, ct);
        if (folioRow.TransferredToAccountAt != null)
            throw new BusinessRuleException("This folio was transferred to the receivables and can no longer change.");

        var reservationId = charge.ReservationId;
        db.Charges.Remove(charge);
        await db.SaveChangesAsync(ct);
        await folio.RefreshInvoiceAsync(reservationId, ct);
    }

    private static ChargeDto Map(Charge c) =>
        new(c.Id, c.ReservationId, c.Category, c.Label, c.Quantity, c.UnitPrice, c.Total, c.PostedAt, c.FolioId, c.BusinessDate);
}
