using Pms.Domain.Enums;

namespace Pms.Application.Features.Invoices;

public interface IInvoiceService
{
    Task<IReadOnlyList<InvoiceDto>> GetAllAsync(CancellationToken ct = default);
    Task<InvoiceDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<InvoiceDto> SetStatusAsync(Guid id, InvoiceStatus status, CancellationToken ct = default);
    /// <param name="language">fr, en or ar; null = the guest's language.</param>
    Task<InvoicePdf> GeneratePdfAsync(Guid id, string? language = null, CancellationToken ct = default);
}
