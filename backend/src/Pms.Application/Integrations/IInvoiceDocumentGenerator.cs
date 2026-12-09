using Pms.Domain.Entities;

namespace Pms.Application.Integrations;

/// <summary>Renders an invoice to a deterministic PDF document (QuestPDF impl).</summary>
public interface IInvoiceDocumentGenerator
{
    /// <param name="charges">The extras of this invoice's folio only.</param>
    /// <param name="billTo">The company paying the invoice, when it is billed to an account.</param>
    /// <param name="language">fr, en or ar (right-to-left); null = French.</param>
    byte[] Generate(Invoice invoice, Tenant tenant, Guest guest, Room room, IReadOnlyList<Charge> charges,
        CompanyAccount? billTo = null, string? language = null);
}

/// <summary>Languages of the documents given to guests and companies.</summary>
public static class DocumentLanguages
{
    public static readonly string[] Supported = ["fr", "en", "ar"];

    public static string Normalize(string? language)
    {
        var code = (language ?? "").Trim().ToLowerInvariant();
        if (code.Length > 2) code = code[..2];
        return Supported.Contains(code) ? code : "fr";
    }
}
