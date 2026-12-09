using Pms.Domain.Common;

namespace Pms.Domain.Entities;

/// <summary>
/// Append-only record of every change to business data (written automatically on
/// save) and of significant actions (login, check-in, night audit…). The database
/// refuses updates and deletes on this table.
/// </summary>
public class AuditLog : TenantEntity
{
    /// <summary>Who did it (e-mail), kept even if the user is later removed.</summary>
    public string? UserName { get; set; }

    public string Action { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }

    /// <summary>Arbitrary JSON payload (stored as jsonb).</summary>
    public string? Details { get; set; }

    public bool Success { get; set; } = true;
    public string? ErrorMessage { get; set; }
    public Guid? UserId { get; set; }
}
