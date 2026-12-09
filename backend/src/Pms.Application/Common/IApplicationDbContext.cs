using Microsoft.EntityFrameworkCore;
using Pms.Domain.Entities;

namespace Pms.Application.Common;

/// <summary>
/// Abstraction over the EF Core context so the Application layer can query/persist
/// without depending on the Infrastructure project. The concrete AppDbContext in
/// Infrastructure implements this and applies tenant filtering + concurrency.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<License> Licenses { get; }
    DbSet<User> Users { get; }
    DbSet<Room> Rooms { get; }
    DbSet<Guest> Guests { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<Staff> Staff { get; }
    DbSet<StaffSchedule> StaffSchedules { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<Payment> Payments { get; }
    DbSet<CashSession> CashSessions { get; }
    DbSet<Charge> Charges { get; }
    DbSet<RatePeriod> RatePeriods { get; }
    DbSet<RatePlan> RatePlans { get; }
    DbSet<RateRestriction> RateRestrictions { get; }
    DbSet<CompanyAccount> CompanyAccounts { get; }
    DbSet<Folio> Folios { get; }
    DbSet<GroupBlock> GroupBlocks { get; }
    DbSet<GroupBlockLine> GroupBlockLines { get; }
    DbSet<NightAudit> NightAudits { get; }
    DbSet<RolePermissionSet> RolePermissionSets { get; }
    DbSet<Channel> Channels { get; }
    DbSet<ChannelMapping> ChannelMappings { get; }
    DbSet<ChannelMessage> ChannelMessages { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Forgets the unsaved changes of a failed unit of work (added rows dropped, edits reverted).</summary>
    void DiscardPendingChanges();

    /// <summary>
    /// Takes a named lock held until the current transaction ends (serialises
    /// inventory checks, night audits…). Must be called inside a transaction.
    /// </summary>
    Task LockAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="operation"/> inside a database transaction that is
    /// committed on success. The whole unit is executed through the provider's
    /// execution strategy, so it is compatible with retry-on-transient-failure
    /// (used to make check-in atomic and resilient).
    /// </summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a lock, held until the current transaction ends, that serialises
    /// invoice numbering for one tenant, so two concurrent check-ins can never
    /// draw the same invoice number. Must be called inside a transaction.
    /// </summary>
    Task LockInvoiceNumberingAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
