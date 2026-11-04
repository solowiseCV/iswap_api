using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class PaymentTransaction : Entity
{
    private PaymentTransaction()
    {
    }

    public PaymentTransaction(
        Guid userId,
        Guid? subscriptionId,
        long amountKobo,
        string currency,
        string providerReference)
    {
        if (userId == Guid.Empty || amountKobo < 0)
        {
            throw new ArgumentException("A payment requires a user and non-negative amount.");
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        }

        if (string.IsNullOrWhiteSpace(providerReference) || providerReference.Trim().Length > 200)
        {
            throw new ArgumentException("A provider reference is required.", nameof(providerReference));
        }

        UserId = userId;
        SubscriptionId = subscriptionId;
        AmountKobo = amountKobo;
        Currency = currency.Trim().ToUpperInvariant();
        ProviderReference = providerReference.Trim();
        Status = PaymentStatus.Initialized;
    }

    public Guid UserId { get; private set; }
    public Guid? SubscriptionId { get; private set; }
    public long AmountKobo { get; private set; }
    public string Currency { get; private set; } = null!;
    public string ProviderReference { get; private set; } = null!;
    public string Provider { get; private set; } = "Paystack";
    public string? ProviderTransactionId { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }

    public void MarkVerified(string providerTransactionId, DateTimeOffset verifiedAt)
    {
        if (string.IsNullOrWhiteSpace(providerTransactionId) || verifiedAt.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Verified payments require a provider id and UTC timestamp.");
        }

        ProviderTransactionId = providerTransactionId.Trim();
        VerifiedAt = verifiedAt;
        Status = PaymentStatus.Successful;
        MarkUpdated();
    }

    public void MarkFailed()
    {
        if (Status != PaymentStatus.Successful)
        {
            Status = PaymentStatus.Failed;
            MarkUpdated();
        }
    }
}
