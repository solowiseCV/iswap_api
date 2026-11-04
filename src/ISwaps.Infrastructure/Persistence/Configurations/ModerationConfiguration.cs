using ISwaps.Domain.Entities;
using ISwaps.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class BlockedUserConfiguration : IEntityTypeConfiguration<BlockedUser>
{
    public void Configure(EntityTypeBuilder<BlockedUser> builder)
    {
        builder.ToTable("BlockedUsers", table =>
            table.HasCheckConstraint("CK_BlockedUsers_DistinctUsers", "\"BlockerUserId\" <> \"BlockedUserId\""));
        builder.HasKey(block => block.Id);
        builder.HasIndex(block => new { block.BlockerUserId, block.BlockedUserId }).IsUnique();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(block => block.BlockerUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(block => block.BlockedUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.ToTable("Reports", table =>
            table.HasCheckConstraint(
                "CK_Reports_AtLeastOneTarget",
                "\"ReportedUserId\" IS NOT NULL OR \"ListingId\" IS NOT NULL OR \"MessageId\" IS NOT NULL OR \"ConversationId\" IS NOT NULL"));
        builder.HasKey(report => report.Id);
        builder.Property(report => report.Reason).HasMaxLength(100).IsRequired();
        builder.Property(report => report.Explanation).HasMaxLength(2000);
        builder.Property(report => report.Status).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(report => new { report.Status, report.CreatedAt });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(report => report.ReporterUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(report => report.ReportedUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(report => report.ResolvedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Listing>().WithMany().HasForeignKey(report => report.ListingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Message>().WithMany().HasForeignKey(report => report.MessageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Conversation>().WithMany().HasForeignKey(report => report.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.Type).HasConversion<string>().HasMaxLength(40);
        builder.Property(notification => notification.Title).HasMaxLength(160).IsRequired();
        builder.Property(notification => notification.Body).HasMaxLength(1000).IsRequired();
        builder.Property(notification => notification.ResourceUrl).HasMaxLength(2048);
        builder.Property(notification => notification.EventKey).HasMaxLength(200);
        builder.HasIndex(notification => new { notification.UserId, notification.ReadAt, notification.CreatedAt });
        builder.HasIndex(notification => new { notification.UserId, notification.EventKey })
            .IsUnique()
            .HasFilter("\"EventKey\" IS NOT NULL")
            .HasDatabaseName("UX_Notifications_UserId_EventKey");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(notification => notification.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
