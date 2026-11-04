using ISwaps.Application.Abstractions.Notifications;
using ISwaps.Domain.Enums;

namespace ISwaps.API.Contracts;

public sealed record NotificationResponse(
    Guid Id,
    NotificationType Type,
    string Title,
    string Body,
    string? ResourceUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record NotificationPageResponse(
    IReadOnlyList<NotificationResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int UnreadCount);

internal static class NotificationContractMapper
{
    public static NotificationPageResponse ToResponse(NotificationPage page) =>
        new(
            page.Items.Select(item => new NotificationResponse(
                item.Id,
                item.Type,
                item.Title,
                item.Body,
                item.ResourceUrl,
                item.CreatedAt,
                item.ReadAt)).ToArray(),
            page.Page,
            page.PageSize,
            page.TotalCount,
            page.UnreadCount);
}
