using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Conversations;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class ConversationApiTests
{
    [Fact]
    public async Task Conversations_enforce_subscription_participation_blocking_read_and_reporting()
    {
        var publisher = new CapturingMessagePublisher();
        using var factory = new AccountApiFactory(conversationMessagePublisher: publisher);
        using var initiatorClient = factory.CreateClient();
        using var recipientClient = factory.CreateClient();
        using var observerClient = factory.CreateClient();
        Guid initiatorId = Guid.Empty;
        Guid recipientId = Guid.Empty;
        Guid observerId = Guid.Empty;
        Guid listingId = Guid.Empty;
        Guid conversationId = Guid.Empty;
        Guid subscriptionPlanId = Guid.Empty;

        try
        {
            var initiator = await CreateUserAsync(factory, $"chat-init-{Guid.NewGuid():N}@example.test");
            initiatorId = initiator.UserId;
            initiatorClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", initiator.AccessToken);

            var recipient = await CreateUserAsync(factory, $"chat-recipient-{Guid.NewGuid():N}@example.test");
            recipientId = recipient.UserId;
            recipientClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", recipient.AccessToken);

            var observer = await CreateUserAsync(factory, $"chat-observer-{Guid.NewGuid():N}@example.test");
            observerId = observer.UserId;
            observerClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", observer.AccessToken);

            listingId = await AddActiveListingAsync(factory, recipientId);
            var createRequest = new
            {
                listingId,
                recipientUserId = recipientId
            };

            var withoutSubscription = await initiatorClient.PostAsJsonAsync(
                "/api/v1/conversations", createRequest);
            Assert.Equal(HttpStatusCode.Forbidden, withoutSubscription.StatusCode);

            subscriptionPlanId = await AddActiveSubscriptionAsync(factory, initiatorId);
            var created = await initiatorClient.PostAsJsonAsync("/api/v1/conversations", createRequest);
            Assert.True(
                created.StatusCode == HttpStatusCode.Created,
                await created.Content.ReadAsStringAsync());
            Assert.NotNull(created.Headers.Location);
            var conversation = await created.Content.ReadFromJsonAsync<ConversationResponse>();
            Assert.NotNull(conversation);
            conversationId = conversation.Id;
            Assert.Equal(recipientId, conversation.OtherParticipantId);

            var duplicate = await initiatorClient.PostAsJsonAsync("/api/v1/conversations", createRequest);
            Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);

            var observerAccess = await observerClient.GetAsync($"/api/v1/conversations/{conversationId}");
            Assert.Equal(HttpStatusCode.NotFound, observerAccess.StatusCode);
            var observerMessages = await observerClient.GetAsync(
                $"/api/v1/conversations/{conversationId}/messages");
            Assert.Equal(HttpStatusCode.NotFound, observerMessages.StatusCode);

            publisher.OnPublish = async (message, cancellationToken) =>
            {
                using var scope = factory.Services.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.True(await database.Messages.AnyAsync(
                    item => item.Id == message.Id, cancellationToken));
            };

            var firstMessage = await initiatorClient.PostAsJsonAsync(
                $"/api/v1/conversations/{conversationId}/messages",
                new { body = "Hello, is this listing available?" });
            Assert.Equal(HttpStatusCode.OK, firstMessage.StatusCode);
            Assert.Equal(1, publisher.PublishedCount);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == recipientId
                    && notification.Type == NotificationType.NewMessage));
            }

            var recipientConversations = await recipientClient.GetFromJsonAsync<
                ConversationPageResponse<ConversationResponse>>("/api/v1/conversations");
            Assert.Equal(1, Assert.Single(recipientConversations!.Items).UnreadCount);

            var read = await recipientClient.PatchAsync(
                $"/api/v1/conversations/{conversationId}/read", content: null);
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            var receipt = await read.Content.ReadFromJsonAsync<ConversationReadReceiptResponse>();
            Assert.Equal(1, receipt!.MessagesMarkedRead);
            recipientConversations = await recipientClient.GetFromJsonAsync<
                ConversationPageResponse<ConversationResponse>>("/api/v1/conversations");
            Assert.Equal(0, Assert.Single(recipientConversations!.Items).UnreadCount);

            var reply = await recipientClient.PostAsJsonAsync(
                $"/api/v1/conversations/{conversationId}/messages",
                new { body = "Yes, it is still available." });
            Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == initiatorId
                    && notification.Type == NotificationType.NewMessage));
            }

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var subscription = await database.Subscriptions.SingleAsync(
                    item => item.UserId == initiatorId);
                subscription.Expire();
                await database.SaveChangesAsync();
            }

            var expiredInitiatorReply = await initiatorClient.PostAsJsonAsync(
                $"/api/v1/conversations/{conversationId}/messages",
                new { body = "I can still reply in this existing conversation." });
            Assert.Equal(HttpStatusCode.OK, expiredInitiatorReply.StatusCode);

            var secondPage = await recipientClient.GetFromJsonAsync<
                ConversationPageResponse<ConversationMessageResponse>>(
                $"/api/v1/conversations/{conversationId}/messages?page=2&pageSize=1");
            Assert.Single(secondPage!.Items);
            Assert.Equal(recipientId, secondPage.Items[0].SenderUserId);

            var report = await recipientClient.PostAsJsonAsync(
                $"/api/v1/conversations/{conversationId}/report",
                new { reason = "Inappropriate behavior", explanation = "Test report." });
            Assert.Equal(HttpStatusCode.NoContent, report.StatusCode);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.True(await database.Reports.AnyAsync(
                    item => item.ConversationId == conversationId
                        && item.ReporterUserId == recipientId
                        && item.ReportedUserId == initiatorId));
            }

            var block = await recipientClient.PostAsync(
                $"/api/v1/users/{initiatorId}/block", content: null);
            Assert.Equal(HttpStatusCode.NoContent, block.StatusCode);

            var blockedSend = await initiatorClient.PostAsJsonAsync(
                $"/api/v1/conversations/{conversationId}/messages",
                new { body = "This should not be delivered." });
            Assert.Equal(HttpStatusCode.Conflict, blockedSend.StatusCode);

            var historyRemainsAvailable = await initiatorClient.GetAsync(
                $"/api/v1/conversations/{conversationId}/messages");
            Assert.Equal(HttpStatusCode.OK, historyRemainsAvailable.StatusCode);
            var blockedDuplicate = await initiatorClient.PostAsJsonAsync(
                "/api/v1/conversations", createRequest);
            Assert.Equal(HttpStatusCode.Forbidden, blockedDuplicate.StatusCode);

            var unblock = await recipientClient.DeleteAsync($"/api/v1/users/{initiatorId}/block");
            Assert.Equal(HttpStatusCode.NoContent, unblock.StatusCode);
            var sendAfterUnblock = await initiatorClient.PostAsJsonAsync(
                $"/api/v1/conversations/{conversationId}/messages",
                new { body = "Thanks for unblocking me." });
            Assert.Equal(HttpStatusCode.OK, sendAfterUnblock.StatusCode);
        }
        finally
        {
            await CleanupAsync(
                factory, [initiatorId, recipientId, observerId], listingId, conversationId, subscriptionPlanId);
        }
    }

    [Fact]
    public async Task Chat_hub_requires_authentication_and_participation_for_group_membership()
    {
        using var factory = new AccountApiFactory();
        using var anonymousClient = factory.CreateClient();
        Guid initiatorId = Guid.Empty;
        Guid recipientId = Guid.Empty;
        Guid observerId = Guid.Empty;
        Guid listingId = Guid.Empty;
        Guid conversationId = Guid.Empty;
        Guid planId = Guid.Empty;

        try
        {
            var unauthorized = await anonymousClient.PostAsync(
                "/hubs/chat/negotiate?negotiateVersion=1", content: null);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

            var initiator = await CreateUserAsync(factory, $"hub-init-{Guid.NewGuid():N}@example.test");
            initiatorId = initiator.UserId;
            var recipient = await CreateUserAsync(factory, $"hub-recipient-{Guid.NewGuid():N}@example.test");
            recipientId = recipient.UserId;
            var observer = await CreateUserAsync(factory, $"hub-observer-{Guid.NewGuid():N}@example.test");
            observerId = observer.UserId;
            listingId = await AddActiveListingAsync(factory, recipientId);
            planId = await AddActiveSubscriptionAsync(factory, initiatorId);

            using var initiatorClient = AuthorizedClient(factory, initiator.AccessToken);
            var response = await initiatorClient.PostAsJsonAsync(
                "/api/v1/conversations",
                new { listingId, recipientUserId = recipientId });
            Assert.True(
                response.StatusCode == HttpStatusCode.Created,
                await response.Content.ReadAsStringAsync());
            conversationId = (await response.Content.ReadFromJsonAsync<ConversationResponse>())!.Id;

            using var initiatorHandler = factory.Server.CreateHandler();
            using var recipientHandler = factory.Server.CreateHandler();
            await using var initiatorConnection = new HubConnectionBuilder()
                .WithUrl("http://localhost/hubs/chat", options =>
                {
                    options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
                    options.HttpMessageHandlerFactory = _ => initiatorHandler;
                    options.AccessTokenProvider = () => Task.FromResult<string?>(initiator.AccessToken);
                })
                .Build();
            await using var recipientConnection = new HubConnectionBuilder()
                .WithUrl("http://localhost/hubs/chat", options =>
                {
                    options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
                    options.HttpMessageHandlerFactory = _ => recipientHandler;
                    options.AccessTokenProvider = () => Task.FromResult<string?>(recipient.AccessToken);
                })
                .Build();
            var deliveredMessage = new TaskCompletionSource<ConversationMessageItem>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            using var receiveHandler = recipientConnection.On<ConversationMessageItem>(
                "ReceiveMessage", message => deliveredMessage.TrySetResult(message));

            await initiatorConnection.StartAsync();
            await recipientConnection.StartAsync();
            await initiatorConnection.InvokeAsync("JoinConversation", conversationId);
            await recipientConnection.InvokeAsync("JoinConversation", conversationId);
            var sentMessage = await initiatorConnection.InvokeAsync<ConversationMessageItem>(
                "SendMessage", conversationId, "Real-time message.");
            var receivedMessage = await deliveredMessage.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(sentMessage.Id, receivedMessage.Id);
            Assert.Equal("Real-time message.", receivedMessage.Body);

            await AssertHubMembershipAsync(factory, observer.AccessToken, conversationId, shouldJoin: false);
        }
        finally
        {
            await CleanupAsync(
                factory, [initiatorId, recipientId, observerId], listingId, conversationId, planId);
        }
    }

    private static async Task AssertHubMembershipAsync(
        AccountApiFactory factory,
        string accessToken,
        Guid conversationId,
        bool shouldJoin)
    {
        using var handler = factory.Server.CreateHandler();
        await using var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/chat", options =>
            {
                options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => handler;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();

        await connection.StartAsync();
        if (shouldJoin)
        {
            await connection.InvokeAsync("JoinConversation", conversationId);
        }
        else
        {
            await Assert.ThrowsAsync<HubException>(
                () => connection.InvokeAsync("JoinConversation", conversationId));
        }
    }

    private static HttpClient AuthorizedClient(AccountApiFactory factory, string accessToken)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private static async Task<(Guid UserId, string AccessToken)> CreateUserAsync(
        AccountApiFactory factory,
        string email)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            EmailConfirmed = true
        };
        var create = await userManager.CreateAsync(user, "Strong-Password-123!");
        Assert.True(create.Succeeded, string.Join("; ", create.Errors.Select(error => error.Description)));
        database.UserProfiles.Add(new UserProfile(user.Id, $"Chat {email[..6]}"));
        await database.SaveChangesAsync();
        var tokenService = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var (accessToken, _) = tokenService.CreateAccessToken(user);
        return (user.Id, accessToken);
    }

    private static async Task<Guid> AddActiveListingAsync(AccountApiFactory factory, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var modelId = await database.DeviceModels
            .AsNoTracking()
            .Select(model => model.Id)
            .FirstAsync();
        var listing = new Listing(
            ownerId,
            modelId,
            ListingIntent.SwapOrSell,
            DeviceCondition.Good,
            "128GB",
            "Black",
            NetworkStatus.Unlocked,
            90,
            100_000,
            "Test listing",
            "Lagos",
            "Ikeja");
        listing.SetExpiry(DateTimeOffset.UtcNow.AddDays(20));
        listing.ChangeStatus(ListingStatus.Active);
        database.Listings.Add(listing);
        await database.SaveChangesAsync();
        return listing.Id;
    }

    private static async Task<Guid> AddActiveSubscriptionAsync(AccountApiFactory factory, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var plan = new SubscriptionPlan($"chat-test-{Guid.NewGuid():N}", 0);
        var subscription = new Subscription(userId, plan.Id, SubscriptionStatus.Pending);
        subscription.Activate(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30));
        database.SubscriptionPlans.Add(plan);
        database.Subscriptions.Add(subscription);
        await database.SaveChangesAsync();
        return plan.Id;
    }

    private static async Task CleanupAsync(
        AccountApiFactory factory,
        Guid[] userIds,
        Guid listingId,
        Guid conversationId,
        Guid planId)
    {
        var ids = userIds.Where(id => id != Guid.Empty).ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var conversationIds = conversationId != Guid.Empty
            ? await database.Conversations
                .Where(conversation => conversation.Id == conversationId)
                .Select(conversation => conversation.Id)
                .ToArrayAsync()
            : listingId != Guid.Empty
                ? await database.Conversations
                    .Where(conversation => conversation.ListingId == listingId)
                    .Select(conversation => conversation.Id)
                    .ToArrayAsync()
                : [];
        if (conversationIds.Length > 0)
        {
            await database.Reports
                .Where(report => report.ConversationId.HasValue
                    && conversationIds.Contains(report.ConversationId.Value))
                .ExecuteDeleteAsync();
            await database.Messages
                .Where(message => conversationIds.Contains(message.ConversationId))
                .ExecuteDeleteAsync();
            await database.Conversations
                .Where(conversation => conversationIds.Contains(conversation.Id))
                .ExecuteDeleteAsync();
        }

        await database.BlockedUsers
            .Where(block => ids.Contains(block.BlockerUserId) || ids.Contains(block.BlockedUserId))
            .ExecuteDeleteAsync();
        if (listingId != Guid.Empty)
        {
            await database.Listings.Where(listing => listing.Id == listingId).ExecuteDeleteAsync();
        }

        await database.Subscriptions.Where(subscription => ids.Contains(subscription.UserId)).ExecuteDeleteAsync();
        if (planId != Guid.Empty)
        {
            await database.SubscriptionPlans.Where(plan => plan.Id == planId).ExecuteDeleteAsync();
        }

        await database.UserProfiles.Where(profile => ids.Contains(profile.Id)).ExecuteDeleteAsync();
        foreach (var userId in ids)
        {
            var user = await database.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId);
            if (user is not null)
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var deleted = await userManager.DeleteAsync(user);
                Assert.True(deleted.Succeeded, string.Join("; ", deleted.Errors.Select(error => error.Description)));
            }
        }
    }

    private sealed class CapturingMessagePublisher : IConversationMessagePublisher
    {
        public int PublishedCount { get; private set; }
        public Func<ConversationMessageItem, CancellationToken, Task>? OnPublish { get; set; }

        public async Task PublishAsync(
            ConversationMessageItem message,
            CancellationToken cancellationToken)
        {
            if (OnPublish is not null)
            {
                await OnPublish(message, cancellationToken);
            }

            PublishedCount++;
        }
    }
}
