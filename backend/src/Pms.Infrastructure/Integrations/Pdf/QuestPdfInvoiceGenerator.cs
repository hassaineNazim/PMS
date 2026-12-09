using Pms.Application.Integrations;
using Pms.Domain.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Pms.Infrastructure.Integrations.Pdf;

/// <summary>
/// Deterministic, DGI-compliant invoice PDF using QuestPDF, in French, English or
/// Arabic (right-to-left; the Arabic glyphs come from the DejaVu Sans system font).
/// </summary>
public class QuestPdfInvoiceGenerator : IInvoiceDocumentGenerator
{
    public byte[] Generate(Invoice invoice, Tenant tenant, Guest guest, Room room, IReadOnlyList<Charge> charges,
        CompanyAccount? billTo = null, string? language = null)
    {
        var lang = DocumentLanguages.Normalize(language);
        var t = PdfText.For(lang);
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(s => s.FontSize(10).FontColor(Colors.Grey.Darken3).FontFamily(Fonts.Lato, "DejaVu Sans"));
                if (PdfText.IsRightToLeft(lang)) page.ContentFromRightToLeft();

                page.Header().Element(c => Header(c, tenant, invoice, t));
                page.Content().Element(c => Body(c, invoice, guest, room, charges, billTo, t, PdfText.IsRightToLeft(lang)));
                page.Footer().Element(c => Footer(c, tenant, t));
            });
        }).GeneratePdf();
    }

    private static void Header(IContainer container, Tenant tenant, Invoice invoice, Func<string, string> t)
    {
        container.Column(outer =>
        {
            outer.Item().Row(row =>
            {
                row.RelativeItem().Column(col =>
                {
                    col.Item().Text(tenant.Name).FontSize(18).Bold().FontColor(Colors.Blue.Darken2);
                    if (!string.IsNullOrWhiteSpace(tenant.LegalName)) col.Item().Text(tenant.LegalName);
                    if (!string.IsNullOrWhiteSpace(tenant.Address)) col.Item().Text(tenant.Address!);
                    col.Item().Text($"{tenant.City} {tenant.Country}".Trim());
                    if (!string.IsNullOrWhiteSpace(tenant.Phone)) col.Item().Text($"{t("phone")} : {tenant.Phone}");
                });
                row.ConstantItem(200).Column(col =>
                {
                    col.Item().AlignRight().Text(t("invoice")).FontSize(20).Bold();
                    col.Item().AlignRight().Text(invoice.Number).FontSize(12).SemiBold();
                    col.Item().AlignRight().Text($"{t("date")} : {invoice.CreatedAt:yyyy-MM-dd}");
                    col.Item().AlignRight().Text($"{t("status")} : {t(invoice.Status.ToString())}");
                    if (invoice.DueDate is DateOnly due)
                        col.Item().AlignRight().Text($"{t("dueDate")} : {due:yyyy-MM-dd}").SemiBold();
                });
            });

            // DGI legal identifiers
            var ids = new List<string>();
            if (!string.IsNullOrWhiteSpace(tenant.TaxId)) ids.Add($"{t("taxId")} : {tenant.TaxId}");
            if (!string.IsNullOrWhiteSpace(tenant.StatId)) ids.Add($"{t("statId")} : {tenant.StatId}");
            if (!string.IsNullOrWhiteSpace(tenant.TradeRegister)) ids.Add($"{t("tradeRegister")} : {tenant.TradeRegister}");
            if (!string.IsNullOrWhiteSpace(tenant.TaxArticle)) ids.Add($"{t("taxArticle")} : {tenant.TaxArticle}");
            if (ids.Count > 0)
                outer.Item().PaddingTop(6).Text(string.Join("   ·   ", ids)).FontSize(8).FontColor(Colors.Grey.Darken1);
        });
    }

    private static void Body(IContainer container, Invoice invoice, Guest guest, Room room, IReadOnlyList<Charge> charges,
        CompanyAccount? billTo, Func<string, string> t, bool rightToLeft)
    {
        container.PaddingVertical(18).Column(col =>
        {
            col.Spacing(14);

            col.Item().Row(row =>
            {
                if (billTo is not null)
                {
                    row.RelativeItem().Background(Colors.Grey.Lighten4).Padding(10).Column(c =>
                    {
                        c.Item().Text(t("billTo")).SemiBold().FontColor(Colors.Grey.Darken1);
                        c.Item().Text(billTo.Name).FontSize(12);
                        if (!string.IsNullOrWhiteSpace(billTo.Address)) c.Item().Text(billTo.Address!);
                        var city = $"{billTo.City} {billTo.Country}".Trim();
                        if (city.Length > 0) c.Item().Text(city);
                        var ids = new List<string>();
                        if (!string.IsNullOrWhiteSpace(billTo.TaxId)) ids.Add($"{t("taxId")} : {billTo.TaxId}");
                        if (!string.IsNullOrWhiteSpace(billTo.StatId)) ids.Add($"{t("statId")} : {billTo.StatId}");
                        if (!string.IsNullOrWhiteSpace(billTo.TradeRegister)) ids.Add($"{t("tradeRegister")} : {billTo.TradeRegister}");
                        if (!string.IsNullOrWhiteSpace(billTo.TaxArticle)) ids.Add($"{t("taxArticle")} : {billTo.TaxArticle}");
                        if (ids.Count > 0) c.Item().Text(string.Join(" · ", ids)).FontSize(8);
                    });
                    row.ConstantItem(12);
                }
                row.RelativeItem().Background(Colors.Grey.Lighten4).Padding(10).Column(c =>
                {
                    c.Item().Text(billTo is null ? t("client") : t("guest")).SemiBold().FontColor(Colors.Grey.Darken1);
                    c.Item().Text(guest.FullName).FontSize(12);
                    if (billTo is null)
                    {
                        if (!string.IsNullOrWhiteSpace(guest.Email)) c.Item().Text(guest.Email!);
                        if (!string.IsNullOrWhiteSpace(guest.Phone)) c.Item().Text(guest.Phone!);
                        if (!string.IsNullOrWhiteSpace(guest.DocumentNumber))
                            c.Item().Text($"{t("document")} : {guest.DocumentType} {guest.DocumentNumber}");
                    }
                });
            });

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(5); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); });
                table.Header(h =>
                {
                    h.Cell().Element(HeaderStyle).Text(t("description"));
                    h.Cell().Element(HeaderStyle).AlignRight().Text(t("qty"));
                    h.Cell().Element(HeaderStyle).AlignRight().Text(t("unitPrice"));
                    h.Cell().Element(HeaderStyle).AlignRight().Text(t("amount"));
                });

                void Line(string label, string qty, string pu, string amount)
                {
                    table.Cell().Element(CellStyle).Text(label);
                    table.Cell().Element(CellStyle).AlignRight().Text(qty);
                    table.Cell().Element(CellStyle).AlignRight().Text(pu);
                    table.Cell().Element(CellStyle).AlignRight().Text(amount);
                }

                if (invoice.RoomSubtotal > 0)
                    Line($"{t("room")} {room.Number} — {t(room.Type.ToString())}\n{invoice.CheckIn:yyyy-MM-dd} {(rightToLeft ? "←" : "→")} {invoice.CheckOut:yyyy-MM-dd}",
                        invoice.Nights.ToString(), Money(invoice.PricePerNight, invoice.Currency), Money(invoice.RoomSubtotal, invoice.Currency));

                if (invoice.MealPlanSubtotal > 0)
                    Line(t("mealPlan"), "", "", Money(invoice.MealPlanSubtotal, invoice.Currency));

                foreach (var ch in charges)
                    Line($"{t(ch.Category.ToString())} — {ch.Label}", ch.Quantity.ToString(),
                        Money(ch.UnitPrice, invoice.Currency), Money(ch.Total, invoice.Currency));
            });

            col.Item().AlignRight().Column(tot =>
            {
                void Total(string label, string value)
                {
                    tot.Item().Row(r =>
                    {
                        r.ConstantItem(170).Text(label);
                        r.ConstantItem(130).AlignRight().Text(value);
                    });
                }

                Total(t("subtotal"), Money(invoice.Subtotal, invoice.Currency));
                Total($"{t("vat")} ({invoice.TaxRate}%)", Money(invoice.TaxAmount, invoice.Currency));
                if (invoice.StampDuty > 0) Total(t("stamp"), Money(invoice.StampDuty, invoice.Currency));
                tot.Item().PaddingTop(4).Row(r =>
                {
                    r.ConstantItem(170).Text(t("total")).Bold().FontSize(13);
                    r.ConstantItem(130).AlignRight().Text(Money(invoice.Total, invoice.Currency)).Bold().FontSize(13);
                });
                Total(t("paid"), Money(invoice.AmountPaid, invoice.Currency));
                tot.Item().Row(r =>
                {
                    var c = invoice.BalanceDue > 0 ? Colors.Red.Darken1 : Colors.Green.Darken1;
                    r.ConstantItem(170).Text(t("balance")).SemiBold().FontColor(c);
                    r.ConstantItem(130).AlignRight().Text(Money(invoice.BalanceDue, invoice.Currency)).SemiBold().FontColor(c);
                });
            });
        });
    }

    private static IContainer HeaderStyle(IContainer c) =>
        c.PaddingVertical(6).BorderBottom(1).BorderColor(Colors.Grey.Medium).DefaultTextStyle(s => s.SemiBold());
    private static IContainer CellStyle(IContainer c) =>
        c.PaddingVertical(6).BorderBottom(1).BorderColor(Colors.Grey.Lighten2);

    private static void Footer(IContainer container, Tenant tenant, Func<string, string> t)
    {
        container.BorderTop(1).BorderColor(Colors.Grey.Lighten2).PaddingTop(6).Column(c =>
        {
            c.Item().AlignCenter().Text(t("legal")).FontSize(8).FontColor(Colors.Grey.Darken1);
            c.Item().AlignCenter().Text($"{tenant.Name} — {t("generated")}").FontSize(8).FontColor(Colors.Grey.Medium);
        });
    }

    private static string Money(decimal amount, string currency) =>
        amount.ToString("N2", System.Globalization.CultureInfo.InvariantCulture) + " " + currency;
}
