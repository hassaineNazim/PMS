using Pms.Domain.Common;
using Pms.Domain.Enums;

namespace Pms.Domain.Entities;

/// <summary>
/// A company, travel agency or tour operator the hotel works with: negotiated
/// rates, deferred billing (city ledger / débiteurs) within a credit limit and
/// payment terms, and commission for agencies.
/// </summary>
public class CompanyAccount : TenantEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public AccountType Type { get; set; } = AccountType.Company;

    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }

    // Algerian legal identifiers, printed on the invoices billed to the account.
    public string? TaxId { get; set; }
    public string? StatId { get; set; }
    public string? TradeRegister { get; set; }
    public string? TaxArticle { get; set; }

    /// <summary>Deferred billing allowed: folios can be transferred to the account's receivables.</summary>
    public bool AllowDirectBilling { get; set; }

    /// <summary>Maximum open receivable balance (0 = no limit).</summary>
    public decimal CreditLimit { get; set; }

    public int PaymentTermsDays { get; set; } = 30;

    /// <summary>Commission owed to an agency on the room revenue it brings.</summary>
    public decimal CommissionPercent { get; set; }

    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}

/// <summary>
/// A bill (window) of a stay. A reservation has a main folio (number 1) and may get
/// more, e.g. the room paid by the company and the extras by the guest. Each folio
/// is invoiced separately.
/// </summary>
public class Folio : TenantEntity
{
    public Guid ReservationId { get; set; }
    public Reservation? Reservation { get; set; }

    /// <summary>1 = main folio.</summary>
    public int Number { get; set; } = 1;
    public string Name { get; set; } = "Principal";

    public FolioPayer Payer { get; set; } = FolioPayer.Guest;
    public Guid? CompanyAccountId { get; set; }
    public CompanyAccount? CompanyAccount { get; set; }

    /// <summary>Set when the balance was transferred to the account's receivables.</summary>
    public DateTimeOffset? TransferredToAccountAt { get; set; }

    public bool IsMain => Number == 1;
}
