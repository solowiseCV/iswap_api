using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Notifications;
using ISwaps.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class NotificationApiTests
{
    [Fact]
    public async Task Notifications_are_private_and_read_state_is_scoped_to_the_current_user()
    {
        using var factory = new AccountApiFactory();
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var firstEmail = $"notification-first-{Guid.NewGuid():N}@example.test";
        var secondEmail = $"notification-second-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var firstUserId = Guid.Empty;
        var secondUserId = Guid.Empty;
        var notificationId = Guid.Empty;

        try
        {
            var firstUser = await RegisterAndLoginAsync(factory, firstClient, firstEmail, password);
            firstUserId = firstUser.UserId;
            firstClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", firstUser.AccessToken);

            var secondUser = await RegisterAndLoginAsync(factory, secondClient, secondEmail, password);
            secondUserId = secondUser.UserId;
            secondClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", secondUser.AccessToken);

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var notification = new Notification(
                    firstUserId,
                    NotificationType.NewMessage,
                    "New message",
                    "You received a new message.",
                    "/api/v1/conversations",
                    $"test-message:{Guid.NewGuid():N}");
                notificationId = notification.Id;
                database.Notifications.Add(notification);
                database.Notifications.Add(new Notification(
                    firstUserId,
                    NotificationType.SubscriptionActivated,
                    "Subscription activated",
                    "Your subscription is active.",
                    "/api/v1/subscriptions/me",
                    $"test-subscription:{Guid.NewGuid():N}"));
                await database.SaveChangesAsync();
            }

            var firstPage = await firstClient.GetAsync("/api/v1/notifications?page=1&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
            using (var json = JsonDocument.Parse(await firstPage.Content.ReadAsStringAsync()))
            {
                Assert.Equal(2, json.RootElement.GetProperty("totalCount").GetInt32());
                Assert.Equal(2, json.RootElement.GetProperty("unreadCount").GetInt32());
            }

            var secondPage = await secondClient.GetAsync("/api/v1/notifications");
            Assert.Equal(HttpStatusCode.OK, secondPage.StatusCode);
            using (var json = JsonDocument.Parse(await secondPage.Content.ReadAsStringAsync()))
            {
                Assert.Equal(0, json.RootElement.GetProperty("totalCount").GetInt32());
            }

            Assert.Equal(
                HttpStatusCode.NoContent,
                (await firstClient.PatchAsync($"/api/v1/notifications/{notificationId}/read", content: null))
                    .StatusCode);
            Assert.Equal(
                HttpStatusCode.NotFound,
                (await secondClient.PatchAsync($"/api/v1/notifications/{notificationId}/read", content: null))
                    .StatusCode);

            var markAll = await firstClient.PatchAsync("/api/v1/notifications/read-all", content: null);
            Assert.Equal(HttpStatusCode.OK, markAll.StatusCode);
            Assert.Equal(1, await markAll.Content.ReadFromJsonAsync<int>());

            var readPage = await firstClient.GetAsync("/api/v1/notifications");
            using (var json = JsonDocument.Parse(await readPage.Content.ReadAsStringAsync()))
            {
                Assert.Equal(0, json.RootElement.GetProperty("unreadCount").GetInt32());
                Assert.All(
                    json.RootElement.GetProperty("items").EnumerateArray(),
                    item => Assert.Equal(JsonValueKind.String, item.GetProperty("readAt").ValueKind));
            }
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, firstUserId);
            await AccountApiTests.DeleteUserAsync(factory, secondUserId);
        }
    }

    [Fact]
    public async Task Subscription_expiry_jobs_are_idempotent_for_reminders_and_expiration()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        var email = $"notification-jobs-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var userId = Guid.Empty;

        try
        {
            var user = await RegisterAndLoginAsync(factory, client, email, password);
            userId = user.UserId;
            Guid planId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                planId = database.SubscriptionPlans.Select(plan => plan.Id).First();
                AddSubscription(database, userId, planId, DateTimeOffset.UtcNow.AddDays(-28), DateTimeOffset.UtcNow.AddDays(2));
                AddSubscription(database, userId, planId, DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow.AddDays(-1));
                await database.SaveChangesAsync();
            }

            using (var scope = factory.Services.CreateScope())
            {
                var jobs = scope.ServiceProvider.GetRequiredService<NotificationBackgroundJobs>();
                Assert.Equal(1, await jobs.SendSubscriptionExpiryRemindersAsync(CancellationToken.None));
                Assert.Equal(0, await jobs.SendSubscriptionExpiryRemindersAsync(CancellationToken.None));
                Assert.Equal(1, await jobs.ExpireSubscriptionsAsync(CancellationToken.None));
                Assert.Equal(0, await jobs.ExpireSubscriptionsAsync(CancellationToken.None));
            }

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var notices = database.Notifications.Where(notification => notification.UserId == userId).ToArray();
                Assert.Single(notices, notification => notification.Type == NotificationType.SubscriptionExpiring);
                Assert.Single(notices, notification => notification.Type == NotificationType.SubscriptionExpired);
            }
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, userId);
        }
    }

    private static void AddSubscription(
        AppDbContext database,
        Guid userId,
        Guid planId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt)
    {
        var subscription = new Subscription(userId, planId, SubscriptionStatus.Pending);
        subscription.Activate(startsAt, endsAt);
        database.Subscriptions.Add(subscription);
    }

    private static async Task<(Guid UserId, string AccessToken)> RegisterAndLoginAsync(
        AccountApiFactory factory,
        HttpClient client,
        string email,
        string password)
    {
        var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            displayName = "Notification Test",
            password
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        using var registrationJson = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
        var userId = registrationJson.RootElement.GetProperty("userId").GetGuid();

        var verification = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new
        {
            email,
            token = factory.EmailSender.GetLatestToken(email, "verification")
        });
        Assert.Equal(HttpStatusCode.NoContent, verification.StatusCode);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        return (userId, loginJson.RootElement.GetProperty("accessToken").GetString()!);
    }
}
