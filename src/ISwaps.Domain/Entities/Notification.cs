using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class Notification : Entity
{
    private Notification()
    {
    }

    public Notification(
        Guid userId,
        NotificationType type,
        string title,
        string body,
        string? resourceUrl = null,
        string? eventKey = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A notification requires a user.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 160)
        {
            throw new ArgumentException("A notification title is required.", nameof(title));
        }

        if (string.IsNullOrWhiteSpace(body) || body.Trim().Length > 1000)
        {
            throw new ArgumentException("A notification body is required.", nameof(body));
        }

        if (resourceUrl?.Length > 2048)
        {
            throw new ArgumentException("Resource URL cannot exceed 2048 characters.", nameof(resourceUrl));
        }

        if (eventKey?.Length > 200)
        {
            throw new ArgumentException("Notification event key cannot exceed 200 characters.", nameof(eventKey));
        }

        UserId = userId;
        Type = type;
        Title = title.Trim();
        Body = body.Trim();
        ResourceUrl = resourceUrl;
        EventKey = eventKey;
    }

    public Guid UserId { get; private set; }
    public NotificationType Type { get; private set; }
    public string Title { get; private set; } = null!;
    public string Body { get; private set; } = null!;
    public string? ResourceUrl { get; private set; }
    public string? EventKey { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    public void MarkRead()
    {
        ReadAt ??= DateTimeOffset.UtcNow;
        MarkUpdated();
    }
}
