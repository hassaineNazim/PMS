using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Pms.Domain.Entities;
using Pms.Domain.Exceptions;

namespace Pms.Application.Common;

/// <summary>Small shared helpers over the data context.</summary>
public static partial class HotelData
{
    /// <summary>The establishment row (tracked), outside the tenant filter.</summary>
    public static async Task<Tenant> TenantAsync(this IApplicationDbContext db, Guid tenantId, CancellationToken ct = default) =>
        await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tenantId, ct)
        ?? throw new NotFoundException(nameof(Tenant), tenantId);

    /// <summary>Appends an explicit business event to the audit trail (saved with the next SaveChanges).</summary>
    public static void Audit(this IApplicationDbContext db, Guid tenantId, string action, string? entityType,
        Guid? entityId, object? details = null, bool success = true, string? error = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details is null ? null : JsonSerializer.Serialize(details),
            Success = success,
            ErrorMessage = error
        });
    }

    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Random, unambiguous upper-case code (confirmation numbers, secrets prefix…).</summary>
    public static string RandomCode(int length) => RandomNumberGenerator.GetString(CodeAlphabet, length);

    /// <summary>A long random secret (HMAC keys).</summary>
    public static string RandomSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    /// <summary>
    /// True when the text contains something that looks like a full payment card
    /// number (13–19 digits, spaces/dashes allowed). Such data must never be stored.
    /// </summary>
    public static bool LooksLikeCardNumber(string? text) =>
        !string.IsNullOrEmpty(text) && CardNumber().IsMatch(text);

    [GeneratedRegex(@"(?:\d[ -]?){13,19}")]
    private static partial Regex CardNumber();
}
