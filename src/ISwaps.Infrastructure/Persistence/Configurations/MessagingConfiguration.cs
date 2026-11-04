using ISwaps.Domain.Entities;
using ISwaps.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("Conversations", table =>
        {
            table.HasCheckConstraint(
                "CK_Conversations_DistinctParticipants",
                "\"ParticipantOneUserId\" <> \"ParticipantTwoUserId\"");
            table.HasCheckConstraint(
                "CK_Conversations_CanonicalParticipantOrder",
                "\"ParticipantOneUserId\" < \"ParticipantTwoUserId\"");
        });
        builder.HasKey(conversation => conversation.Id);
        builder.HasIndex(conversation => new
        {
            conversation.ListingId,
            conversation.ParticipantOneUserId,
            conversation.ParticipantTwoUserId
        }).IsUnique();
        builder.HasOne<Listing>().WithMany().HasForeignKey(conversation => conversation.ListingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(conversation => conversation.ParticipantOneUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(conversation => conversation.ParticipantTwoUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("Messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Body).HasMaxLength(5000).IsRequired();
        builder.HasIndex(message => new { message.ConversationId, message.CreatedAt });
        builder.HasOne<Conversation>().WithMany(conversation => conversation.Messages)
            .HasForeignKey(message => message.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(message => message.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MessageAttachmentConfiguration : IEntityTypeConfiguration<MessageAttachment>
{
    public void Configure(EntityTypeBuilder<MessageAttachment> builder)
    {
        builder.ToTable("MessageAttachments", table =>
            table.HasCheckConstraint("CK_MessageAttachments_SizeBytes", "\"SizeBytes\" > 0"));
        builder.HasKey(attachment => attachment.Id);
        builder.Property(attachment => attachment.FileUrl).HasMaxLength(2048).IsRequired();
        builder.Property(attachment => attachment.ContentType).HasMaxLength(120).IsRequired();
        builder.HasOne<Message>().WithMany(message => message.Attachments)
            .HasForeignKey(attachment => attachment.MessageId).OnDelete(DeleteBehavior.Cascade);
    }
}
