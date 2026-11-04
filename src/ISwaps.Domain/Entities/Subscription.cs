using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class Subscription : Entity
{
    private Subscription()
    {
    }

    public Subscription(Guid userId, Guid planId, SubscriptionStatus status)
    {
        if (userId == Guid.Empty || planId == Guid.Empty)
        {
            throw new ArgumentException("A subscription requires a user and plan.");
        }

        UserId = userId;
        SubscriptionPlanId = planId;
        Status = status;
    }

    public Guid UserId { get; private set; }
    public Guid SubscriptionPlanId { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public DateTimeOffset? StartsAt { get; private set; }
    public DateTimeOffset? EndsAt { get; private set; }
    public bool AutoRenewEnabled { get; private set; }
    public string? PaystackSubscriptionCode { get; private set; }
    public string? ProtectedPaystackEmailToken { get; private set; }
    public DateTimeOffset? LastPaymentFailedAt { get; private set; }
    public ICollection<PaymentTransaction> PaymentTransactions { get; private set; } = new List<PaymentTransaction>();

    public void SetAutoRenewConsent(bool enabled)
    {
        AutoRenewEnabled = enabled;
        MarkUpdated();
    }

    public void Activate(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        if (startsAt.Offset != TimeSpan.Zero || endsAt.Offset != TimeSpan.Zero || endsAt <= startsAt)
        {
            throw new ArgumentException("Subscription dates must be ordered UTC timestamps.");
        }

        StartsAt = startsAt;
        EndsAt = endsAt;
        Status = SubscriptionStatus.Active;
        LastPaymentFailedAt = null;
        MarkUpdated();
    }

    public void Extend(DateTimeOffset endsAt)
    {
        if (endsAt.Offset != TimeSpan.Zero || EndsAt is null || endsAt <= EndsAt.Value)
        {
            throw new ArgumentException("A renewal must extend the subscription end using a UTC timestamp.");
        }

        EndsAt = endsAt;
        Status = SubscriptionStatus.Active;
        LastPaymentFailedAt = null;
        MarkUpdated();
    }

    public void SetPaystackRenewalDetails(string subscriptionCode, string protectedEmailToken)
    {
        if (string.IsNullOrWhiteSpace(subscriptionCode)
            || subscriptionCode.Length > 100
            || string.IsNullOrWhiteSpace(protectedEmailToken)
            || protectedEmailToken.Length > 2000)
        {
            throw new ArgumentException("Valid Paystack renewal details are required.");
        }

        PaystackSubscriptionCode = subscriptionCode.Trim();
        ProtectedPaystackEmailToken = protectedEmailToken;
        MarkUpdated();
    }

    public void CancelAutoRenewal()
    {
        AutoRenewEnabled = false;
        ProtectedPaystackEmailToken = null;
        MarkUpdated();
    }

    public void CancelPending()
    {
        if (Status == SubscriptionStatus.Pending)
        {
            Status = SubscriptionStatus.Cancelled;
            AutoRenewEnabled = false;
            ProtectedPaystackEmailToken = null;
            MarkUpdated();
        }
    }

    public void RecordPaymentFailure(DateTimeOffset failedAt)
    {
        if (failedAt.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Payment failure time must be UTC.", nameof(failedAt));
        }

        LastPaymentFailedAt = failedAt;
        if (Status == SubscriptionStatus.Active)
        {
            Status = SubscriptionStatus.PastDue;
        }

        MarkUpdated();
    }

    public void Expire()
    {
        if (Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue)
        {
            Status = SubscriptionStatus.Expired;
            MarkUpdated();
        }
    }
}
