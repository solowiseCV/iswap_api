using ISwaps.Domain.Enums;

namespace ISwaps.Application.Abstractions.Notifications;

public sealed record NotificationItem(
    Guid Id,
    NotificationType Type,
    string Title,
    string Body,
    string? ResourceUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record NotificationPage(
    IReadOnlyList<NotificationItem> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int UnreadCount);

public enum NotificationOperationStatus
{
    Succeeded,
    InvalidInput,
    NotFound
}

public sealed record NotificationResult<T>(
    NotificationOperationStatus Status,
    T? Value = default);
