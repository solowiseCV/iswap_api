using ISwaps.Application.Abstractions.Notifications;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Notifications;

public sealed class NotificationService(AppDbContext dbContext) : INotificationService
{
    public async Task<NotificationResult<NotificationPage>> GetAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return new NotificationResult<NotificationPage>(NotificationOperationStatus.InvalidInput);
        }

        var notifications = dbContext.Notifications.AsNoTracking()
            .Where(notification => notification.UserId == userId);
        var totalCount = await notifications.CountAsync(cancellationToken);
        var unreadCount = await notifications.CountAsync(
            notification => notification.ReadAt == null,
            cancellationToken);
        var items = await notifications
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(notification => new NotificationItem(
                notification.Id,
                notification.Type,
                notification.Title,
                notification.Body,
                notification.ResourceUrl,
                notification.CreatedAt,
                notification.ReadAt))
            .ToArrayAsync(cancellationToken);

        return new NotificationResult<NotificationPage>(
            NotificationOperationStatus.Succeeded,
            new NotificationPage(items, page, pageSize, totalCount, unreadCount));
    }

    public async Task<NotificationResult<bool>> MarkReadAsync(
        Guid userId,
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        var notification = await dbContext.Notifications.SingleOrDefaultAsync(
            candidate => candidate.Id == notificationId && candidate.UserId == userId,
            cancellationToken);
        if (notification is null)
        {
            return new NotificationResult<bool>(NotificationOperationStatus.NotFound);
        }

        notification.MarkRead();
        await dbContext.SaveChangesAsync(cancellationToken);
        return new NotificationResult<bool>(NotificationOperationStatus.Succeeded, true);
    }

    public async Task<int> MarkAllReadAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await dbContext.Notifications
            .Where(notification => notification.UserId == userId && notification.ReadAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(notification => notification.ReadAt, now)
                    .SetProperty(notification => notification.UpdatedAt, now),
                cancellationToken);
    }

    private static bool IsValidPage(int page, int pageSize) =>
        page > 0
        && pageSize is >= 1 and <= 100
        && (long)(page - 1) * pageSize <= int.MaxValue;
}
