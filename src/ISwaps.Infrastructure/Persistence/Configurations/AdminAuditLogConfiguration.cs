using ISwaps.Domain.Entities;
using ISwaps.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class AdminAuditLogConfiguration : IEntityTypeConfiguration<AdminAuditLog>
{
    public void Configure(EntityTypeBuilder<AdminAuditLog> builder)
    {
        builder.ToTable("AdminAuditLogs");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Action).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.TargetType).HasMaxLength(80).IsRequired();
        builder.Property(entry => entry.Reason).HasMaxLength(500).IsRequired();
        builder.HasIndex(entry => new { entry.TargetType, entry.TargetId, entry.CreatedAt });
        builder.HasIndex(entry => new { entry.ActorUserId, entry.CreatedAt });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entry => entry.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
