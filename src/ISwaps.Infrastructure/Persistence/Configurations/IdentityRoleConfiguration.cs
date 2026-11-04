using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class IdentityRoleConfiguration : IEntityTypeConfiguration<IdentityRole<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityRole<Guid>> builder)
    {
        builder.HasData(new IdentityRole<Guid>
        {
            Id = Guid.Parse("30000000-0000-0000-0000-000000000001"),
            Name = "Admin",
            NormalizedName = "ADMIN",
            ConcurrencyStamp = "30000000-0000-0000-0000-000000000001"
        });
    }
}
