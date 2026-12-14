using Pms.Domain.Common;

namespace Pms.Domain.Entities;

/// <summary>
/// Tracks consecutive invoice numbers per tenant and per calendar year.
/// Used to generate collision-free, strictly sequential invoice numbers under high concurrency.
/// </summary>
public class TenantInvoiceSequence : ITenantEntity
{
    public Guid TenantId { get; set; }
    public int Year { get; set; }
    public int LastSequence { get; set; }
}
