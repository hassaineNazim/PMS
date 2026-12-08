using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Pms.Infrastructure.Persistence.Configurations;

public class LoginThrottleConfiguration : IEntityTypeConfiguration<LoginThrottleEntry>
{
    public void Configure(EntityTypeBuilder<LoginThrottleEntry> b)
    {
        b.ToTable("login_throttles");
        b.HasKey(e => e.Key);
        b.Property(e => e.Key).HasMaxLength(64);
    }
}
