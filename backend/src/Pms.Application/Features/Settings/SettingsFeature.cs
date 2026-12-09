using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Entities;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Settings;

/// <param name="BusinessDate">Read-only: moved by the night audit.</param>
/// <param name="Slug">Read-only: address of the public booking engine (/book/{slug}).</param>
public record TenantSettingsDto(
    string Name, string LegalName, string? Address, string? City, string? Country,
    string? Phone, string? ContactEmail, string Currency, decimal DefaultTaxRate,
    string? TaxId, string? StatId, string? TradeRegister, string? TaxArticle,
    bool FiscalStampEnabled, decimal FiscalStampRate, decimal FiscalStampMinimum,
    decimal BreakfastSupplement, decimal HalfBoardSupplement, decimal FullBoardSupplement,
    string? TimeZoneId = null, TimeOnly? CheckInTime = null, TimeOnly? CheckOutTime = null,
    bool? BookingEngineEnabled = null, DateOnly? BusinessDate = null, string? Slug = null);

public interface ISettingsService
{
    Task<TenantSettingsDto> GetAsync(CancellationToken ct = default);
    Task<TenantSettingsDto> UpdateAsync(TenantSettingsDto dto, CancellationToken ct = default);
}

public class SettingsService(IApplicationDbContext db, ICurrentTenant tenant) : ISettingsService
{
    public async Task<TenantSettingsDto> GetAsync(CancellationToken ct = default) => Map(await LoadAsync(ct));

    public async Task<TenantSettingsDto> UpdateAsync(TenantSettingsDto d, CancellationToken ct = default)
    {
        var t = await LoadAsync(ct);
        t.Name = d.Name; t.LegalName = d.LegalName; t.Address = d.Address; t.City = d.City;
        t.Country = d.Country; t.Phone = d.Phone; t.ContactEmail = d.ContactEmail;
        t.Currency = d.Currency; t.DefaultTaxRate = d.DefaultTaxRate;
        t.TaxId = d.TaxId; t.StatId = d.StatId; t.TradeRegister = d.TradeRegister; t.TaxArticle = d.TaxArticle;
        t.FiscalStampEnabled = d.FiscalStampEnabled; t.FiscalStampRate = d.FiscalStampRate;
        t.FiscalStampMinimum = d.FiscalStampMinimum;
        t.BreakfastSupplement = d.BreakfastSupplement; t.HalfBoardSupplement = d.HalfBoardSupplement;
        t.FullBoardSupplement = d.FullBoardSupplement;
        if (!string.IsNullOrWhiteSpace(d.TimeZoneId))
        {
            try { TimeZoneInfo.FindSystemTimeZoneById(d.TimeZoneId.Trim()); }
            catch (Exception) { throw new BusinessRuleException($"Unknown time zone '{d.TimeZoneId}'."); }
            t.TimeZoneId = d.TimeZoneId.Trim();
        }
        if (d.CheckInTime is TimeOnly ci) t.CheckInTime = ci;
        if (d.CheckOutTime is TimeOnly co) t.CheckOutTime = co;
        if (d.BookingEngineEnabled is bool be) t.BookingEngineEnabled = be;
        t.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Map(t);
    }

    private async Task<Tenant> LoadAsync(CancellationToken ct) =>
        await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tenant.TenantId, ct)
        ?? throw new NotFoundException(nameof(Tenant), tenant.TenantId);

    private static TenantSettingsDto Map(Tenant t) => new(
        t.Name, t.LegalName, t.Address, t.City, t.Country, t.Phone, t.ContactEmail, t.Currency, t.DefaultTaxRate,
        t.TaxId, t.StatId, t.TradeRegister, t.TaxArticle, t.FiscalStampEnabled, t.FiscalStampRate, t.FiscalStampMinimum,
        t.BreakfastSupplement, t.HalfBoardSupplement, t.FullBoardSupplement,
        t.TimeZoneId, t.CheckInTime, t.CheckOutTime, t.BookingEngineEnabled, t.BusinessDate, t.Slug);
}
