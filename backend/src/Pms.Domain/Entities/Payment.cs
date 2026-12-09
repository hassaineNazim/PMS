using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// A payment movement against a reservation/folio. A reservation can have several
/// payments (deposit at booking + balance at departure). Distinct from an Invoice
/// (which states what is owed); payments state what was actually received.
/// </summary>
public class Payment : TenantEntity
{
    public Guid ReservationId { get; set; }
    public Reservation? Reservation { get; set; }

    public Guid? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }

    public Guid? GuestId { get; set; }

    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    public PaymentType Type { get; set; } = PaymentType.Balance;

    /// <summary>Droit de timbre charged on this payment (cash only).</summary>
    public decimal StampDuty { get; set; }

    public string? Reference { get; set; }
    public string? Notes { get; set; }

    public Guid? CashSessionId { get; set; }
    public Guid? UserId { get; set; }

    /// <summary>Folio of the stay the payment settles (null = main folio).</summary>
    public Guid? FolioId { get; set; }

    /// <summary>Hotel business day of the payment (locked once the day is closed).</summary>
    public DateOnly BusinessDate { get; set; }

    public DateTimeOffset PaidAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Signed amount applied to the bill (+ in, − refund), excluding the stamp.</summary>
    public decimal SignedAmount => Type == PaymentType.Refund ? -Amount : Amount;

    /// <summary>
    /// Signed total actually collected from the guest: the amount plus the droit de
    /// timbre, which is paid on top of a cash receipt. This is what settles the
    /// folio (whose total includes the stamp) and what enters the cash drawer.
    /// </summary>
    public decimal SignedCollected => SignedAmount + StampDuty;
}
