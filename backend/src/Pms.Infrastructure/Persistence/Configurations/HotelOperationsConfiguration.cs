using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pms.Domain.Entities;

namespace Pms.Infrastructure.Persistence.Configurations;

public class RatePlanConfiguration : IEntityTypeConfiguration<RatePlan>
{
    public void Configure(EntityTypeBuilder<RatePlan> b)
    {
        b.ToTable("rate_plans");
        b.HasKey(p => p.Id);
        b.Property(p => p.Code).IsRequired().HasMaxLength(20);
        b.Property(p => p.Name).IsRequired().HasMaxLength(120);
        b.Property(p => p.Description).HasMaxLength(1000);
        b.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.IncludedMealPlan).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.PriceAdjustmentPercent).HasPrecision(6, 2);
        b.Property(p => p.PriceAdjustmentAmount).HasPrecision(10, 2);
        b.Property(p => p.CancellationPenalty).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.CancellationPenaltyPercent).HasPrecision(5, 2);
        b.Property(p => p.NoShowPenalty).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.NoShowPenaltyPercent).HasPrecision(5, 2);
        b.Property(p => p.DepositRule).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.DepositPercent).HasPrecision(5, 2);
        b.HasIndex(p => new { p.TenantId, p.Code }).IsUnique();
    }
}

public class RateRestrictionConfiguration : IEntityTypeConfiguration<RateRestriction>
{
    public void Configure(EntityTypeBuilder<RateRestriction> b)
    {
        b.ToTable("rate_restrictions");
        b.HasKey(r => r.Id);
        b.Property(r => r.RoomType).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(r => new { r.TenantId, r.Date, r.RatePlanId, r.RoomType }).IsUnique().AreNullsDistinct(false);
    }
}

public class CompanyAccountConfiguration : IEntityTypeConfiguration<CompanyAccount>
{
    public void Configure(EntityTypeBuilder<CompanyAccount> b)
    {
        b.ToTable("company_accounts");
        b.HasKey(a => a.Id);
        b.Property(a => a.Code).IsRequired().HasMaxLength(20);
        b.Property(a => a.Name).IsRequired().HasMaxLength(200);
        b.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.ContactName).HasMaxLength(150);
        b.Property(a => a.Email).HasMaxLength(255);
        b.Property(a => a.Phone).HasMaxLength(40);
        b.Property(a => a.Address).HasMaxLength(300);
        b.Property(a => a.City).HasMaxLength(100);
        b.Property(a => a.Country).HasMaxLength(100);
        b.Property(a => a.TaxId).HasMaxLength(30);
        b.Property(a => a.StatId).HasMaxLength(30);
        b.Property(a => a.TradeRegister).HasMaxLength(40);
        b.Property(a => a.TaxArticle).HasMaxLength(40);
        b.Property(a => a.CreditLimit).HasPrecision(14, 2);
        b.Property(a => a.CommissionPercent).HasPrecision(5, 2);
        b.Property(a => a.Notes).HasMaxLength(2000);
        b.HasIndex(a => new { a.TenantId, a.Code }).IsUnique();
    }
}

public class FolioConfiguration : IEntityTypeConfiguration<Folio>
{
    public void Configure(EntityTypeBuilder<Folio> b)
    {
        b.ToTable("folios");
        b.HasKey(f => f.Id);
        b.Property(f => f.Name).IsRequired().HasMaxLength(100);
        b.Property(f => f.Payer).HasConversion<string>().HasMaxLength(20);
        b.Ignore(f => f.IsMain);
        b.HasOne(f => f.Reservation).WithMany().HasForeignKey(f => f.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne(f => f.CompanyAccount).WithMany().HasForeignKey(f => f.CompanyAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(f => new { f.ReservationId, f.Number }).IsUnique();
    }
}

public class GroupBlockConfiguration : IEntityTypeConfiguration<GroupBlock>
{
    public void Configure(EntityTypeBuilder<GroupBlock> b)
    {
        b.ToTable("group_blocks");
        b.HasKey(g => g.Id);
        b.Property(g => g.Code).IsRequired().HasMaxLength(20);
        b.Property(g => g.Name).IsRequired().HasMaxLength(200);
        b.Property(g => g.ContactName).HasMaxLength(150);
        b.Property(g => g.ContactEmail).HasMaxLength(255);
        b.Property(g => g.ContactPhone).HasMaxLength(40);
        b.Property(g => g.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.MealPlan).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.Notes).HasMaxLength(2000);
        b.Ignore(g => g.HoldsInventory);
        b.HasOne(g => g.CompanyAccount).WithMany().HasForeignKey(g => g.CompanyAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasMany(g => g.Lines).WithOne(l => l.GroupBlock!).HasForeignKey(l => l.GroupBlockId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(g => new { g.TenantId, g.Code }).IsUnique();
        b.HasIndex(g => new { g.TenantId, g.ArrivalDate, g.DepartureDate });
    }
}

public class GroupBlockLineConfiguration : IEntityTypeConfiguration<GroupBlockLine>
{
    public void Configure(EntityTypeBuilder<GroupBlockLine> b)
    {
        b.ToTable("group_block_lines");
        b.HasKey(l => l.Id);
        b.Property(l => l.RoomType).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.RatePerNight).HasPrecision(10, 2);
    }
}

public class NightAuditConfiguration : IEntityTypeConfiguration<NightAudit>
{
    public void Configure(EntityTypeBuilder<NightAudit> b)
    {
        b.ToTable("night_audits");
        b.HasKey(n => n.Id);
        b.Property(n => n.UserName).HasMaxLength(255);
        foreach (var p in new[] { nameof(NightAudit.RoomRevenue), nameof(NightAudit.MealPlanRevenue),
                     nameof(NightAudit.ExtrasRevenue), nameof(NightAudit.PaymentsTotal),
                     nameof(NightAudit.AverageDailyRate), nameof(NightAudit.RevPar) })
            b.Property<decimal>(p).HasPrecision(14, 2);
        b.Property(n => n.OccupancyRate).HasPrecision(5, 1);
        b.Property(n => n.Details).HasColumnType("jsonb");
        // One closing per business day: a second concurrent run fails here.
        b.HasIndex(n => new { n.TenantId, n.BusinessDate }).IsUnique();
    }
}

public class RolePermissionSetConfiguration : IEntityTypeConfiguration<RolePermissionSet>
{
    public void Configure(EntityTypeBuilder<RolePermissionSet> b)
    {
        b.ToTable("role_permissions");
        b.HasKey(r => r.Id);
        b.Property(r => r.Role).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(r => new { r.TenantId, r.Role }).IsUnique();
    }
}

public class ChannelConfiguration : IEntityTypeConfiguration<Channel>
{
    public void Configure(EntityTypeBuilder<Channel> b)
    {
        b.ToTable("channels");
        b.HasKey(c => c.Id);
        b.Property(c => c.Code).IsRequired().HasMaxLength(20);
        b.Property(c => c.Name).IsRequired().HasMaxLength(120);
        b.Property(c => c.CommissionPercent).HasPrecision(5, 2);
        b.Property(c => c.Secret).IsRequired().HasMaxLength(100);
        b.Property(c => c.PushUrl).HasMaxLength(500);
        b.Property(c => c.PushApiKey).HasMaxLength(200);
        b.Property(c => c.LastPushError).HasMaxLength(1000);
        b.Property(c => c.LastPushHash).HasMaxLength(64);
        b.HasMany(c => c.Mappings).WithOne(m => m.Channel!).HasForeignKey(m => m.ChannelId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
    }
}

public class ChannelMappingConfiguration : IEntityTypeConfiguration<ChannelMapping>
{
    public void Configure(EntityTypeBuilder<ChannelMapping> b)
    {
        b.ToTable("channel_mappings");
        b.HasKey(m => m.Id);
        b.Property(m => m.RoomType).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.ExternalRoomCode).IsRequired().HasMaxLength(60);
        b.Property(m => m.ExternalRateCode).IsRequired().HasMaxLength(60);
        b.HasIndex(m => new { m.ChannelId, m.ExternalRoomCode, m.ExternalRateCode }).IsUnique();
    }
}

public class ChannelMessageConfiguration : IEntityTypeConfiguration<ChannelMessage>
{
    public void Configure(EntityTypeBuilder<ChannelMessage> b)
    {
        b.ToTable("channel_messages");
        b.HasKey(m => m.Id);
        b.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.ExternalReference).HasMaxLength(80);
        b.Property(m => m.Error).HasMaxLength(1000);
        b.Property(m => m.Payload).HasColumnType("jsonb");
        b.HasIndex(m => new { m.ChannelId, m.CreatedAt });
    }
}
