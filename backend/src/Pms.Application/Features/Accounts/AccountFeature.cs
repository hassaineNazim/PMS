using System.Text;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Features.Payments;
using Pms.Application.Integrations;
using Pms.Domain.Entities;
using Pms.Domain.Enums;
using Pms.Domain.Exceptions;

namespace Pms.Application.Features.Accounts;

public record AccountDto(
    Guid Id, string Code, string Name, AccountType Type, string? ContactName, string? Email, string? Phone,
    string? Address, string? City, string? Country, string? TaxId, string? StatId, string? TradeRegister,
    string? TaxArticle, bool AllowDirectBilling, decimal CreditLimit, int PaymentTermsDays,
    decimal CommissionPercent, bool IsActive, string? Notes, decimal OpenBalance);

public record SaveAccountRequest(
    string Code, string Name, AccountType Type, string? ContactName, string? Email, string? Phone,
    string? Address, string? City, string? Country, string? TaxId, string? StatId, string? TradeRegister,
    string? TaxArticle, bool AllowDirectBilling, decimal CreditLimit, int PaymentTermsDays,
    decimal CommissionPercent, bool IsActive, string? Notes);

public class SaveAccountValidator : AbstractValidator<SaveAccountRequest>
{
    public SaveAccountValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("The code may only contain letters, digits, '-' and '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PaymentTermsDays).InclusiveBetween(0, 365);
        RuleFor(x => x.CommissionPercent).InclusiveBetween(0, 100);
    }
}

public record ReceivableDto(Guid InvoiceId, string Number, DateOnly IssuedOn, DateOnly? DueDate, string GuestName,
    string? RoomNumber, decimal Total, decimal Paid, decimal Balance, int DaysOverdue, int ReminderCount,
    DateTimeOffset? LastReminderAt, InvoiceStatus Status);

public record AgingDto(decimal Current, decimal Days1To30, decimal Days31To60, decimal Days61To90, decimal Over90, decimal Total);

public record StatementDto(AccountDto Account, AgingDto Aging, IReadOnlyList<ReceivableDto> Invoices, string Currency);

public record AgingRowDto(Guid AccountId, string Code, string Name, AccountType Type, decimal CreditLimit, AgingDto Aging);

public record AccountPaymentRequest(Guid InvoiceId, decimal Amount, PaymentMethod Method, string? Reference);

public record CommissionRowDto(string Source, string Name, decimal CommissionPercent, int Stays, int RoomNights,
    decimal RoomRevenue, decimal Commission);

public interface IAccountService
{
    Task<IReadOnlyList<AccountDto>> GetAllAsync(AccountType? type, CancellationToken ct = default);
    Task<AccountDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<AccountDto> CreateAsync(SaveAccountRequest request, CancellationToken ct = default);
    Task<AccountDto> UpdateAsync(Guid id, SaveAccountRequest request, CancellationToken ct = default);
    Task<StatementDto> GetStatementAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AgingRowDto>> GetAgingAsync(CancellationToken ct = default);
    Task<StatementDto> RecordPaymentAsync(Guid id, AccountPaymentRequest request, CancellationToken ct = default);

    /// <summary>Sends a reminder of the overdue invoices to the account e-mail.</summary>
    Task<int> SendReminderAsync(Guid id, CancellationToken ct = default);

    /// <summary>Commissions owed to agencies and channels on stays departing in the period.</summary>
    Task<IReadOnlyList<CommissionRowDto>> GetCommissionsAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
}

public class AccountService(
    IApplicationDbContext db,
    ICurrentTenant tenant,
    IPaymentService payments,
    INotificationProvider notifications) : IAccountService
{
    public async Task<IReadOnlyList<AccountDto>> GetAllAsync(AccountType? type, CancellationToken ct = default)
    {
        var query = db.CompanyAccounts.AsQueryable();
        if (type.HasValue) query = query.Where(a => a.Type == type.Value);
        var list = await query.OrderBy(a => a.Name).ToListAsync(ct);
        var balances = await OpenBalancesAsync(ct);
        return list.Select(a => Map(a, balances.GetValueOrDefault(a.Id))).ToList();
    }

    public async Task<AccountDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var a = await LoadAsync(id, ct);
        var balances = await OpenBalancesAsync(ct);
        return Map(a, balances.GetValueOrDefault(id));
    }

    public async Task<AccountDto> CreateAsync(SaveAccountRequest r, CancellationToken ct = default)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.CompanyAccounts.AnyAsync(a => a.Code == code, ct))
            throw new ConflictException($"An account with code {code} already exists.");
        var account = new CompanyAccount { TenantId = tenant.TenantId };
        Apply(account, r);
        db.CompanyAccounts.Add(account);
        await db.SaveChangesAsync(ct);
        return Map(account, 0);
    }

    public async Task<AccountDto> UpdateAsync(Guid id, SaveAccountRequest r, CancellationToken ct = default)
    {
        var account = await LoadAsync(id, ct);
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.CompanyAccounts.AnyAsync(a => a.Code == code && a.Id != id, ct))
            throw new ConflictException($"An account with code {code} already exists.");
        Apply(account, r);
        account.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<StatementDto> GetStatementAsync(Guid id, CancellationToken ct = default)
    {
        var account = await LoadAsync(id, ct);
        var t = await db.TenantAsync(tenant.TenantId, ct);
        var invoices = await db.Invoices.Include(i => i.Guest).Include(i => i.Room)
            .Where(i => i.CompanyAccountId == id && i.DueDate != null && i.Status != InvoiceStatus.Cancelled)
            .OrderBy(i => i.DueDate).ToListAsync(ct);

        var rows = invoices.Select(i => ToReceivable(i, t.BusinessDate)).ToList();
        var aging = Aging(rows.Where(r => r.Balance > 0));
        return new StatementDto(Map(account, aging.Total), aging, rows, t.Currency);
    }

    public async Task<IReadOnlyList<AgingRowDto>> GetAgingAsync(CancellationToken ct = default)
    {
        var t = await db.TenantAsync(tenant.TenantId, ct);
        var open = await db.Invoices.Include(i => i.Guest)
            .Where(i => i.CompanyAccountId != null && i.DueDate != null && i.BalanceDue > 0 && i.Status != InvoiceStatus.Cancelled)
            .ToListAsync(ct);
        var accounts = await db.CompanyAccounts.ToDictionaryAsync(a => a.Id, ct);
        return open.GroupBy(i => i.CompanyAccountId!.Value)
            .Where(g => accounts.ContainsKey(g.Key))
            .Select(g =>
            {
                var a = accounts[g.Key];
                return new AgingRowDto(a.Id, a.Code, a.Name, a.Type, a.CreditLimit,
                    Aging(g.Select(i => ToReceivable(i, t.BusinessDate))));
            })
            .OrderByDescending(r => r.Aging.Total).ToList();
    }

    public async Task<StatementDto> RecordPaymentAsync(Guid id, AccountPaymentRequest request, CancellationToken ct = default)
    {
        _ = await LoadAsync(id, ct);
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == request.InvoiceId && i.CompanyAccountId == id, ct)
            ?? throw new BusinessRuleException("This invoice is not a receivable of the account.");
        if (request.Amount <= 0) throw new BusinessRuleException("The amount must be positive.");
        if (request.Amount > invoice.BalanceDue)
            throw new BusinessRuleException($"The amount exceeds the balance due ({invoice.BalanceDue:N2}).");

        await payments.RecordAsync(new RecordPaymentRequest(invoice.ReservationId, request.Amount, request.Method,
            PaymentType.Balance, request.Reference, $"Règlement débiteur {invoice.Number}", invoice.FolioId), ct);
        return await GetStatementAsync(id, ct);
    }

    public async Task<int> SendReminderAsync(Guid id, CancellationToken ct = default)
    {
        var account = await LoadAsync(id, ct);
        if (string.IsNullOrWhiteSpace(account.Email))
            throw new BusinessRuleException($"No e-mail address for {account.Name}.");
        var statement = await GetStatementAsync(id, ct);
        var overdue = statement.Invoices.Where(i => i.Balance > 0 && i.DaysOverdue > 0).ToList();
        if (overdue.Count == 0) throw new BusinessRuleException("No overdue invoice for this account.");

        var t = await db.TenantAsync(tenant.TenantId, ct);
        var body = new StringBuilder()
            .AppendLine($"Madame, Monsieur,")
            .AppendLine()
            .AppendLine($"Sauf erreur de notre part, les factures suivantes de {t.Name} restent impayées :")
            .AppendLine();
        foreach (var i in overdue)
            body.AppendLine($"- {i.Number} du {i.IssuedOn:dd/MM/yyyy}, échue le {i.DueDate:dd/MM/yyyy} : {i.Balance:N2} {t.Currency}");
        body.AppendLine().AppendLine($"Total dû : {overdue.Sum(i => i.Balance):N2} {t.Currency}")
            .AppendLine().AppendLine("Merci de procéder au règlement dans les meilleurs délais.")
            .AppendLine().AppendLine(t.Name);

        var sent = await notifications.SendAsync(account.Email!, $"{t.Name} — relance factures impayées", body.ToString(), ct);
        if (!sent) throw new BusinessRuleException("The reminder could not be sent.");

        var ids = overdue.Select(i => i.InvoiceId).ToList();
        var rows = await db.Invoices.Where(i => ids.Contains(i.Id)).ToListAsync(ct);
        foreach (var inv in rows)
        {
            inv.ReminderCount++;
            inv.LastReminderAt = DateTimeOffset.UtcNow;
        }
        db.Audit(tenant.TenantId, "receivables_reminder", nameof(CompanyAccount), id,
            new { to = account.Email, invoices = overdue.Select(i => i.Number), total = overdue.Sum(i => i.Balance) });
        await db.SaveChangesAsync(ct);
        return overdue.Count;
    }

    public async Task<IReadOnlyList<CommissionRowDto>> GetCommissionsAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var stays = await db.Reservations
            .Include(r => r.AgencyAccount).Include(r => r.Channel)
            .Where(r => r.Status == ReservationStatus.CheckedOut && r.CheckOut >= from && r.CheckOut <= to
                        && (r.AgencyAccountId != null || r.ChannelId != null))
            .ToListAsync(ct);

        var rows = new List<CommissionRowDto>();
        foreach (var g in stays.Where(r => r.AgencyAccount != null).GroupBy(r => r.AgencyAccount!))
            rows.Add(Commission("agency", g.Key.Name, g.Key.CommissionPercent, g.ToList()));
        foreach (var g in stays.Where(r => r.AgencyAccount == null && r.Channel != null).GroupBy(r => r.Channel!))
            rows.Add(Commission("channel", g.Key.Name, g.Key.CommissionPercent, g.ToList()));
        return rows.OrderByDescending(r => r.Commission).ToList();
    }

    private static CommissionRowDto Commission(string source, string name, decimal pct, List<Reservation> stays)
    {
        var revenue = decimal.Round(stays.Sum(s => s.TotalAmount), 2);
        return new CommissionRowDto(source, name, pct, stays.Count, stays.Sum(s => s.Nights), revenue,
            decimal.Round(revenue * pct / 100m, 2));
    }

    private static ReceivableDto ToReceivable(Invoice i, DateOnly today)
    {
        var overdue = i.DueDate is DateOnly due && i.BalanceDue > 0 ? Math.Max(0, today.DayNumber - due.DayNumber) : 0;
        return new ReceivableDto(i.Id, i.Number, DateOnly.FromDateTime(i.CreatedAt.UtcDateTime), i.DueDate,
            i.Guest?.FullName ?? "", i.Room?.Number, i.Total, i.AmountPaid, i.BalanceDue, overdue,
            i.ReminderCount, i.LastReminderAt, i.Status);
    }

    /// <summary>Open balances bucketed by days past due.</summary>
    public static AgingDto Aging(IEnumerable<ReceivableDto> rows)
    {
        decimal current = 0, d30 = 0, d60 = 0, d90 = 0, over = 0;
        foreach (var r in rows.Where(r => r.Balance > 0))
        {
            switch (r.DaysOverdue)
            {
                case 0: current += r.Balance; break;
                case <= 30: d30 += r.Balance; break;
                case <= 60: d60 += r.Balance; break;
                case <= 90: d90 += r.Balance; break;
                default: over += r.Balance; break;
            }
        }
        return new AgingDto(current, d30, d60, d90, over, current + d30 + d60 + d90 + over);
    }

    private async Task<Dictionary<Guid, decimal>> OpenBalancesAsync(CancellationToken ct)
    {
        var rows = await db.Invoices
            .Where(i => i.CompanyAccountId != null && i.DueDate != null && i.BalanceDue > 0 && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new { Account = i.CompanyAccountId!.Value, i.BalanceDue }).ToListAsync(ct);
        return rows.GroupBy(r => r.Account).ToDictionary(g => g.Key, g => g.Sum(r => r.BalanceDue));
    }

    private async Task<CompanyAccount> LoadAsync(Guid id, CancellationToken ct) =>
        await db.CompanyAccounts.FirstOrDefaultAsync(a => a.Id == id, ct)
        ?? throw new NotFoundException(nameof(CompanyAccount), id);

    private static void Apply(CompanyAccount a, SaveAccountRequest r)
    {
        a.Code = r.Code.Trim().ToUpperInvariant();
        a.Name = r.Name.Trim();
        a.Type = r.Type;
        a.ContactName = r.ContactName?.Trim();
        a.Email = r.Email?.Trim();
        a.Phone = r.Phone?.Trim();
        a.Address = r.Address?.Trim();
        a.City = r.City?.Trim();
        a.Country = r.Country?.Trim();
        a.TaxId = r.TaxId?.Trim();
        a.StatId = r.StatId?.Trim();
        a.TradeRegister = r.TradeRegister?.Trim();
        a.TaxArticle = r.TaxArticle?.Trim();
        a.AllowDirectBilling = r.AllowDirectBilling;
        a.CreditLimit = r.CreditLimit;
        a.PaymentTermsDays = r.PaymentTermsDays;
        a.CommissionPercent = r.CommissionPercent;
        a.IsActive = r.IsActive;
        a.Notes = r.Notes?.Trim();
    }

    private static AccountDto Map(CompanyAccount a, decimal openBalance) => new(
        a.Id, a.Code, a.Name, a.Type, a.ContactName, a.Email, a.Phone, a.Address, a.City, a.Country,
        a.TaxId, a.StatId, a.TradeRegister, a.TaxArticle, a.AllowDirectBilling, a.CreditLimit,
        a.PaymentTermsDays, a.CommissionPercent, a.IsActive, a.Notes, openBalance);
}
