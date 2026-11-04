namespace ISwaps.Application.Abstractions.Notifications;

public interface INotificationService
{
    Task<NotificationResult<NotificationPage>> GetAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<NotificationResult<bool>> MarkReadAsync(
        Guid userId,
        Guid notificationId,
        CancellationToken cancellationToken);

    Task<int> MarkAllReadAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
