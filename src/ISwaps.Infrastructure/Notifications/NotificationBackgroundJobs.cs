using Hangfire;
using ISwaps.Application.Abstractions.Subscriptions;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Notifications;

public sealed class NotificationBackgroundJobs(
    ISubscriptionService subscriptionService,
    AppDbContext dbContext)
{
    [AutomaticRetry(Attempts = 5, OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public Task<int> ExpireSubscriptionsAsync(CancellationToken cancellationToken) =>
        subscriptionService.ExpireSubscriptionsAsync(cancellationToken);

    [AutomaticRetry(Attempts = 5, OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task<int> SendSubscriptionExpiryRemindersAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var subscriptions = await (
                from subscription in dbContext.Subscriptions.AsNoTracking()
                join user in dbContext.Users.AsNoTracking() on subscription.UserId equals user.Id
                where !user.IsDisabled
                    && user.EmailConfirmed
                    && (subscription.Status == SubscriptionStatus.Active
                        || subscription.Status == SubscriptionStatus.PastDue)
                    && subscription.StartsAt <= now
                    && subscription.EndsAt > now
                    && subscription.EndsAt <= now.AddDays(3)
                select new
                {
                    subscription.Id,
                    subscription.UserId,
                    subscription.EndsAt
                })
            .ToArrayAsync(cancellationToken);

        if (subscriptions.Length == 0)
        {
            return 0;
        }

        var eventKeys = subscriptions
            .Select(subscription => $"subscription-expiring:{subscription.Id}")
            .ToArray();
        var existingEventKeys = (await dbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.EventKey != null
                && eventKeys.Contains(notification.EventKey))
            .Select(notification => notification.EventKey!)
            .ToArrayAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var pendingReminders = subscriptions
            .Where(subscription => !existingEventKeys.Contains($"subscription-expiring:{subscription.Id}"))
            .ToArray();

        foreach (var subscription in pendingReminders)
        {
            dbContext.Notifications.Add(new Notification(
                subscription.UserId,
                NotificationType.SubscriptionExpiring,
                "Subscription expiring soon",
                $"Your subscription will expire on {subscription.EndsAt!.Value:yyyy-MM-dd} UTC.",
                "/api/v1/subscriptions/me",
                $"subscription-expiring:{subscription.Id}"));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return pendingReminders.Length;
    }
}
