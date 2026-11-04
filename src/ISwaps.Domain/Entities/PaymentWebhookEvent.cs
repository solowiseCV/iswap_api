using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class PaymentWebhookEvent : Entity
{
    private PaymentWebhookEvent()
    {
    }

    public PaymentWebhookEvent(string provider, string eventReference, string eventType)
    {
        if (string.IsNullOrWhiteSpace(provider) || provider.Trim().Length > 50)
        {
            throw new ArgumentException("A provider is required.", nameof(provider));
        }

        if (string.IsNullOrWhiteSpace(eventReference) || eventReference.Trim().Length > 200)
        {
            throw new ArgumentException("A unique event reference is required.", nameof(eventReference));
        }

        if (string.IsNullOrWhiteSpace(eventType) || eventType.Trim().Length > 100)
        {
            throw new ArgumentException("An event type is required.", nameof(eventType));
        }

        Provider = provider.Trim();
        EventReference = eventReference.Trim();
        EventType = eventType.Trim();
    }

    public string Provider { get; private set; } = null!;
    public string EventReference { get; private set; } = null!;
    public string EventType { get; private set; } = null!;
    public DateTimeOffset? ProcessedAt { get; private set; }

    public void MarkProcessed()
    {
        ProcessedAt = DateTimeOffset.UtcNow;
        MarkUpdated();
    }
}
