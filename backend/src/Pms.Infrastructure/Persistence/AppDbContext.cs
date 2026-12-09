using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pms.Application.Common;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Exceptions;

namespace Pms.Infrastructure.Persistence;

/// <summary>
/// EF Core context implementing <see cref="IApplicationDbContext"/>. Responsibilities:
///  - applies a global query filter so every tenant-scoped query is automatically
///    constrained to the current tenant (data isolation),
///  - stamps UpdatedAt on save,
///  - enables PostgreSQL xmin optimistic concurrency for booking-critical tables,
///  - translates PostgreSQL unique/exclusion violations into domain ConflictExceptions.
/// </summary>
public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentTenant currentTenant,
    ICurrentUser? currentUser = null)
    : DbContext(options), IApplicationDbContext
{
    public DbSet<RatePlan> RatePlans => Set<RatePlan>();
    public DbSet<RateRestriction> RateRestrictions => Set<RateRestriction>();
    public DbSet<CompanyAccount> CompanyAccounts => Set<CompanyAccount>();
    public DbSet<Folio> Folios => Set<Folio>();
    public DbSet<GroupBlock> GroupBlocks => Set<GroupBlock>();
    public DbSet<GroupBlockLine> GroupBlockLines => Set<GroupBlockLine>();
    public DbSet<NightAudit> NightAudits => Set<NightAudit>();
    public DbSet<RolePermissionSet> RolePermissionSets => Set<RolePermissionSet>();
    public DbSet<Channel> Channels => Set<Channel>();
    public DbSet<ChannelMapping> ChannelMappings => Set<ChannelMapping>();
    public DbSet<ChannelMessage> ChannelMessages => Set<ChannelMessage>();

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<License> Licenses => Set<License>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<StaffSchedule> StaffSchedules => Set<StaffSchedule>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<Charge> Charges => Set<Charge>();
    public DbSet<RatePeriod> RatePeriods => Set<RatePeriod>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Global multi-tenant query filter for every ITenantEntity. Each filter
        // references the context property CurrentTenantId; EF re-evaluates that
        // against the live context instance per query, so one cached model serves
        // every tenant safely.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ITenantEntity).IsAssignableFrom(entityType.ClrType))
            {
                var filter = (LambdaExpression)BuildTenantFilterMethod
                    .MakeGenericMethod(entityType.ClrType)
                    .Invoke(this, null)!;
                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(filter);
            }

            // Optimistic concurrency via PostgreSQL's xmin system column. Mapped as a
            // shadow property so two receptionists editing the same row can't silently
            // overwrite each other (a DbUpdateConcurrencyException is raised instead).
            if (Database.IsNpgsql() && typeof(Entity).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Property<uint>("xmin")
                    .HasColumnName("xmin")
                    .HasColumnType("xid")
                    .ValueGeneratedOnAddOrUpdate()
                    .IsConcurrencyToken();
            }
        }

        base.OnModelCreating(modelBuilder);
    }

    private static readonly System.Reflection.MethodInfo BuildTenantFilterMethod =
        typeof(AppDbContext).GetMethod(nameof(BuildTenantFilter),
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    private LambdaExpression BuildTenantFilter<TEntity>() where TEntity : class, ITenantEntity
    {
        // Closes over `this`; EF rewrites the context reference per query instance.
        Expression<Func<TEntity, bool>> filter = e => e.TenantId == CurrentTenantId;
        return filter;
    }

    /// <summary>Exposed so the global query filter can reference the live tenant id.</summary>
    public Guid CurrentTenantId => currentTenant.TenantId;

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampTimestamps();
        WriteAuditTrail();
        try
        {
            var count = await base.SaveChangesAsync(cancellationToken);
            _pendingAudit.Clear();
            return count;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This record was changed by someone else meanwhile. Reload and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg)
        {
            // 23P01 = exclusion_violation (overlapping booking), 23505 = unique_violation.
            if (pg.SqlState is "23P01")
                throw new ConflictException("The room is already booked for the selected dates.");
            if (pg.SqlState is "23505")
                throw new ConflictException("A record with the same unique value already exists.");
            throw;
        }
    }

    // ---- Automatic audit trail ----

    /// <summary>Entities that are logs themselves.</summary>
    private static readonly HashSet<Type> NotAudited = [typeof(AuditLog), typeof(ChannelMessage)];

    /// <summary>Technical or noisy columns left out of the trail.</summary>
    private static readonly HashSet<string> IgnoredProperties =
    [
        "xmin", nameof(Entity.CreatedAt), nameof(Entity.UpdatedAt), nameof(ITenantEntity.TenantId),
        nameof(User.LastLoginAt), nameof(Channel.LastPushAt), nameof(Channel.LastPushSuccess),
        nameof(Channel.LastPushError), nameof(Channel.LastPushHash)
    ];

    /// <summary>Secrets: the trail only says they changed.</summary>
    private static readonly HashSet<string> SecretProperties =
        [nameof(User.PasswordHash), nameof(Channel.Secret), nameof(Channel.PushApiKey)];

    private readonly List<AuditLog> _pendingAudit = [];

    private void WriteAuditTrail()
    {
        // A failed save may be retried: drop the rows generated by the previous attempt.
        foreach (var stale in _pendingAudit)
            if (Entry(stale).State == EntityState.Added) Entry(stale).State = EntityState.Detached;
        _pendingAudit.Clear();

        var entries = ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                        && e.Entity is Entity && !NotAudited.Contains(e.Entity.GetType()))
            .ToList();

        foreach (var entry in entries)
        {
            var tenantId = entry.Entity switch
            {
                ITenantEntity t => t.TenantId,
                Tenant t => t.Id,
                _ => Guid.Empty
            };
            if (tenantId == Guid.Empty) continue;

            var changes = new Dictionary<string, object?>();
            foreach (var prop in entry.Properties)
            {
                var name = prop.Metadata.Name;
                if (IgnoredProperties.Contains(name)) continue;
                var secret = SecretProperties.Contains(name);
                switch (entry.State)
                {
                    case EntityState.Added when prop.CurrentValue is not null:
                        changes[name] = secret ? "***" : prop.CurrentValue;
                        break;
                    case EntityState.Deleted:
                        changes[name] = secret ? "***" : prop.OriginalValue;
                        break;
                    case EntityState.Modified when prop.IsModified && !Equals(prop.OriginalValue, prop.CurrentValue):
                        changes[name] = secret ? new object?[] { "***", "***" } : new[] { prop.OriginalValue, prop.CurrentValue };
                        break;
                }
            }
            if (entry.State == EntityState.Modified && changes.Count == 0) continue;

            var type = entry.Entity.GetType().Name;
            var verb = entry.State switch
            {
                EntityState.Added => "created",
                EntityState.Deleted => "deleted",
                _ => "updated"
            };
            var log = new AuditLog
            {
                TenantId = tenantId,
                Action = $"{char.ToLowerInvariant(type[0])}{type[1..]}.{verb}",
                EntityType = type,
                EntityId = ((Entity)entry.Entity).Id,
                Details = System.Text.Json.JsonSerializer.Serialize(changes),
                UserId = currentUser?.UserId,
                UserName = currentUser?.Email
            };
            AuditLogs.Add(log);
            _pendingAudit.Add(log);
        }

        // Explicit business events written by services: stamp the author.
        foreach (var e in ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added))
        {
            e.Entity.UserId ??= currentUser?.UserId;
            e.Entity.UserName ??= currentUser?.Email;
        }
    }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
    {
        // Join the ambient transaction when one is already open (nested service calls).
        if (Database.CurrentTransaction is not null)
        {
            await operation(cancellationToken);
            return;
        }
        var strategy = Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await Database.BeginTransactionAsync(cancellationToken);
            await operation(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public Task LockInvoiceNumberingAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        LockAsync($"invoice-number:{tenantId}", cancellationToken);

    public async Task LockAsync(string key, CancellationToken cancellationToken = default)
    {
        // Transaction-scoped advisory lock: released automatically on commit/rollback.
        // Other providers (EF InMemory in unit tests) have no concurrency to guard against.
        if (!Database.IsNpgsql()) return;
        await Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    public void DiscardPendingChanges()
    {
        _pendingAudit.Clear();
        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    break;
                case EntityState.Modified:
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    break;
                case EntityState.Deleted:
                    entry.State = EntityState.Unchanged;
                    break;
            }
        }
    }

    private void StampTimestamps()
    {
        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Modified)
                entry.Entity.UpdatedAt = DateTimeOffset.UtcNow;
        }
    }
}
