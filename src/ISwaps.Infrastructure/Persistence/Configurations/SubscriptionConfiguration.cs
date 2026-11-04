using ISwaps.Domain.Entities;
using ISwaps.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class SubscriptionPlanConfiguration : IEntityTypeConfiguration<SubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<SubscriptionPlan> builder)
    {
        builder.ToTable("SubscriptionPlans", table =>
        {
            table.HasCheckConstraint("CK_SubscriptionPlans_AmountKobo", "\"AmountKobo\" >= 0");
            table.HasCheckConstraint("CK_SubscriptionPlans_DurationDays", "\"DurationDays\" > 0");
        });
        builder.HasKey(plan => plan.Id);
        builder.Property(plan => plan.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(plan => plan.Name).IsUnique();
    }
}

public sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable("Subscriptions", table =>
            table.HasCheckConstraint(
                "CK_Subscriptions_DateRange",
                "\"StartsAt\" IS NULL OR \"EndsAt\" IS NULL OR \"EndsAt\" > \"StartsAt\""));
        builder.HasKey(subscription => subscription.Id);
        builder.Property(subscription => subscription.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(subscription => subscription.AutoRenewEnabled).HasDefaultValue(false);
        builder.Property(subscription => subscription.PaystackSubscriptionCode).HasMaxLength(100);
        builder.Property(subscription => subscription.ProtectedPaystackEmailToken).HasMaxLength(2000);
        builder.HasIndex(subscription => new { subscription.UserId, subscription.Status, subscription.EndsAt });
        builder.HasIndex(subscription => subscription.PaystackSubscriptionCode)
            .IsUnique()
            .HasFilter("\"PaystackSubscriptionCode\" IS NOT NULL");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(subscription => subscription.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionPlan>().WithMany().HasForeignKey(subscription => subscription.SubscriptionPlanId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("PaymentTransactions", table =>
            table.HasCheckConstraint("CK_PaymentTransactions_AmountKobo", "\"AmountKobo\" >= 0"));
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
        builder.Property(payment => payment.Provider).HasMaxLength(50).IsRequired();
        builder.Property(payment => payment.ProviderReference).HasMaxLength(200).IsRequired();
        builder.Property(payment => payment.ProviderTransactionId).HasMaxLength(200);
        builder.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(payment => payment.ProviderReference).IsUnique();
        builder.HasIndex(payment => new { payment.Provider, payment.ProviderTransactionId })
            .IsUnique()
            .HasFilter("\"ProviderTransactionId\" IS NOT NULL");
        builder.HasIndex(payment => new { payment.UserId, payment.CreatedAt });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(payment => payment.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Subscription>().WithMany(subscription => subscription.PaymentTransactions)
            .HasForeignKey(payment => payment.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PaymentWebhookEventConfiguration : IEntityTypeConfiguration<PaymentWebhookEvent>
{
    public void Configure(EntityTypeBuilder<PaymentWebhookEvent> builder)
    {
        builder.ToTable("PaymentWebhookEvents");
        builder.HasKey(paymentEvent => paymentEvent.Id);
        builder.Property(paymentEvent => paymentEvent.Provider).HasMaxLength(50).IsRequired();
        builder.Property(paymentEvent => paymentEvent.EventReference).HasMaxLength(200).IsRequired();
        builder.Property(paymentEvent => paymentEvent.EventType).HasMaxLength(100).IsRequired();
        builder.HasIndex(paymentEvent => new { paymentEvent.Provider, paymentEvent.EventReference }).IsUnique();
    }
}
