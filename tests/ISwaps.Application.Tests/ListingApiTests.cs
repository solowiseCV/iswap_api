using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Application.Abstractions.Listings;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class ListingApiTests
{
    [Fact]
    public async Task Listing_drafts_are_private_and_publication_enforces_subscription_limit_and_expiry()
    {
        using var factory = new AccountApiFactory();
        using var ownerClient = factory.CreateClient();
        using var otherClient = factory.CreateClient();
        var ownerEmail = $"listing-owner-{Guid.NewGuid():N}@example.test";
        var otherEmail = $"listing-other-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var ownerId = Guid.Empty;
        var otherId = Guid.Empty;
        Guid planId = Guid.Empty;

        try
        {
            var owner = await RegisterAndLoginAsync(factory, ownerClient, ownerEmail, password);
            ownerId = owner.UserId;
            ownerClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", owner.AccessToken);

            var other = await RegisterAndLoginAsync(factory, otherClient, otherEmail, password);
            otherId = other.UserId;
            otherClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", other.AccessToken);

            Guid modelId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                modelId = database.DeviceModels.Select(model => model.Id).First();
            }

            var description = $"phase5-listing-{Guid.NewGuid():N}";
            var firstListingId = await CreateDraftAsync(ownerClient, modelId, description);
            var ownerRead = await ownerClient.GetAsync($"/api/v1/listings/{firstListingId}");
            Assert.Equal(HttpStatusCode.OK, ownerRead.StatusCode);

            using (var anonymousClient = factory.CreateClient())
            {
                var hiddenDraft = await anonymousClient.GetAsync($"/api/v1/listings/{firstListingId}");
                Assert.Equal(HttpStatusCode.NotFound, hiddenDraft.StatusCode);
            }

            var updateByOther = await otherClient.PutAsJsonAsync(
                $"/api/v1/listings/{firstListingId}",
                CreateListingRequest(modelId, description));
            Assert.Equal(HttpStatusCode.NotFound, updateByOther.StatusCode);
            var removeByOther = await otherClient.DeleteAsync($"/api/v1/listings/{firstListingId}");
            Assert.Equal(HttpStatusCode.NotFound, removeByOther.StatusCode);

            var publishWithoutSubscription = await ChangeStatusAsync(
                ownerClient, firstListingId, "Active");
            Assert.Equal(HttpStatusCode.Conflict, publishWithoutSubscription.StatusCode);

            var invalidSellOnly = await ownerClient.PostAsJsonAsync(
                "/api/v1/listings",
                CreateListingRequest(modelId, description, intent: "SellOnly"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidSellOnly.StatusCode);

            var subscriptionEnd = await AddActiveSubscriptionAsync(factory, ownerId);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                planId = database.Subscriptions
                    .Where(subscription => subscription.UserId == ownerId)
                    .Select(subscription => subscription.SubscriptionPlanId)
                    .Single();
            }

            var swapOnlyDraft = await CreateDraftAsync(
                ownerClient,
                modelId,
                description,
                intent: "SwapOnly");
            var publishWithoutSwapPreference = await ChangeStatusAsync(
                ownerClient, swapOnlyDraft, "Active");
            Assert.Equal(HttpStatusCode.BadRequest, publishWithoutSwapPreference.StatusCode);

            var listingIds = new List<Guid> { firstListingId };
            for (var index = 1; index < 4; index++)
            {
                listingIds.Add(await CreateDraftAsync(ownerClient, modelId, description));
            }

            foreach (var listingId in listingIds.Take(3))
            {
                var publish = await ChangeStatusAsync(ownerClient, listingId, "Active");
                Assert.Equal(HttpStatusCode.OK, publish.StatusCode);
                using var published = JsonDocument.Parse(await publish.Content.ReadAsStringAsync());
                Assert.Equal("Active", published.RootElement.GetProperty("status").GetString());
                Assert.Equal(
                    subscriptionEnd.ToUnixTimeSeconds(),
                    published.RootElement.GetProperty("expiresAt").GetDateTimeOffset().ToUnixTimeSeconds());
            }

            var overLimit = await ChangeStatusAsync(ownerClient, listingIds[3], "Active");
            Assert.Equal(HttpStatusCode.Conflict, overLimit.StatusCode);

            var pause = await ChangeStatusAsync(ownerClient, listingIds[0], "Paused");
            Assert.Equal(HttpStatusCode.OK, pause.StatusCode);
            var publishAfterPause = await ChangeStatusAsync(ownerClient, listingIds[3], "Active");
            Assert.Equal(HttpStatusCode.OK, publishAfterPause.StatusCode);

            var publicListings = await ownerClient.GetAsync(
                $"/api/v1/listings?search={Uri.EscapeDataString(description)}&pageSize=100");
            Assert.Equal(HttpStatusCode.OK, publicListings.StatusCode);
            using var publicJson = JsonDocument.Parse(await publicListings.Content.ReadAsStringAsync());
            Assert.Equal(3, publicJson.RootElement.GetProperty("totalCount").GetInt32());

            var sold = await ChangeStatusAsync(ownerClient, listingIds[1], "Sold");
            Assert.Equal(HttpStatusCode.OK, sold.StatusCode);
            var cannotRepublishSoldListing = await ChangeStatusAsync(
                ownerClient, listingIds[1], "Active");
            Assert.Equal(HttpStatusCode.Conflict, cannotRepublishSoldListing.StatusCode);
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, ownerId);
            await AccountApiTests.DeleteUserAsync(factory, otherId);
            if (planId != Guid.Empty)
            {
                using var scope = factory.Services.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (!database.Subscriptions.Any(subscription => subscription.SubscriptionPlanId == planId))
                {
                    var plan = await database.SubscriptionPlans.FindAsync(planId);
                    if (plan is not null)
                    {
                        database.SubscriptionPlans.Remove(plan);
                        await database.SaveChangesAsync();
                    }
                }
            }
        }
    }

    [Fact]
    public async Task Discovery_filters_are_combinable_and_saved_listings_are_private_and_public_only()
    {
        using var factory = new AccountApiFactory();
        using var ownerClient = factory.CreateClient();
        using var saverClient = factory.CreateClient();
        using var otherClient = factory.CreateClient();
        var ownerEmail = $"discovery-owner-{Guid.NewGuid():N}@example.test";
        var saverEmail = $"discovery-saver-{Guid.NewGuid():N}@example.test";
        var otherEmail = $"discovery-other-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var ownerId = Guid.Empty;
        var saverId = Guid.Empty;
        var otherId = Guid.Empty;

        try
        {
            var owner = await RegisterAndLoginAsync(factory, ownerClient, ownerEmail, password);
            ownerId = owner.UserId;
            ownerClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", owner.AccessToken);

            var saver = await RegisterAndLoginAsync(factory, saverClient, saverEmail, password);
            saverId = saver.UserId;
            saverClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", saver.AccessToken);

            var other = await RegisterAndLoginAsync(factory, otherClient, otherEmail, password);
            otherId = other.UserId;
            otherClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", other.AccessToken);

            Guid modelId;
            Guid brandId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var model = database.DeviceModels.OrderBy(candidate => candidate.Name).First();
                modelId = model.Id;
                brandId = model.BrandId;
            }

            await AddActiveSubscriptionAsync(factory, ownerId);
            var searchTerm = $"phase9-discovery-{Guid.NewGuid():N}";
            var matchingId = await CreateAndPublishAsync(
                ownerClient, modelId, searchTerm, "SwapOrSell", "Good", "128 GB", 5_000_000, "Lagos", "Ikeja");
            var cheaperSellOnlyId = await CreateAndPublishAsync(
                ownerClient, modelId, searchTerm, "SellOnly", "Fair", "256 GB", 4_000_000, "Abuja", "Ikeja");
            var newerSwapId = await CreateAndPublishAsync(
                ownerClient, modelId, searchTerm, "SwapOrSell", "Good", "128 GB", 6_500_000, "Lagos", "Victoria Island");

            var combinedFilter = await ownerClient.GetAsync(
                $"/api/v1/listings/search?search={searchTerm}&state=lagos&city=IKEJA"
                + $"&brandId={brandId}&modelId={modelId}&condition=Good&storage=128%20GB"
                + "&minimumPriceKobo=4000000&maximumPriceKobo=5500000&swapAvailable=true&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, combinedFilter.StatusCode);
            using (var json = JsonDocument.Parse(await combinedFilter.Content.ReadAsStringAsync()))
            {
                Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
                Assert.Equal(
                    matchingId,
                    json.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
            }

            var ascendingPrices = await ownerClient.GetAsync(
                $"/api/v1/listings?search={searchTerm}&sortOrder=PriceAscending&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, ascendingPrices.StatusCode);
            using (var json = JsonDocument.Parse(await ascendingPrices.Content.ReadAsStringAsync()))
            {
                var orderedIds = json.RootElement.GetProperty("items")
                    .EnumerateArray()
                    .Select(item => item.GetProperty("id").GetGuid())
                    .ToArray();
                Assert.Equal(new[] { cheaperSellOnlyId, matchingId, newerSwapId }, orderedIds);
            }

            var secondPricePage = await ownerClient.GetAsync(
                $"/api/v1/listings?search={searchTerm}&sortOrder=PriceAscending&page=2&pageSize=1");
            Assert.Equal(HttpStatusCode.OK, secondPricePage.StatusCode);
            using (var json = JsonDocument.Parse(await secondPricePage.Content.ReadAsStringAsync()))
            {
                Assert.Equal(
                    matchingId,
                    json.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
            }

            var priceDescending = await ownerClient.GetAsync(
                $"/api/v1/listings?search={searchTerm}&sortOrder=PriceDescending&page=1&pageSize=1");
            Assert.Equal(HttpStatusCode.OK, priceDescending.StatusCode);
            using (var json = JsonDocument.Parse(await priceDescending.Content.ReadAsStringAsync()))
            {
                Assert.Equal(
                    newerSwapId,
                    json.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
            }

            Assert.Equal(
                HttpStatusCode.BadRequest,
                (await ownerClient.GetAsync(
                    "/api/v1/listings?minimumPriceKobo=5000000&maximumPriceKobo=100")).StatusCode);

            Assert.Equal(
                HttpStatusCode.NoContent,
                (await saverClient.PostAsync(
                    $"/api/v1/saved-listings/{matchingId}", content: null)).StatusCode);
            Assert.Equal(
                HttpStatusCode.NoContent,
                (await saverClient.PostAsync(
                    $"/api/v1/saved-listings/{matchingId}", content: null)).StatusCode);
            Assert.Equal(
                HttpStatusCode.NotFound,
                (await saverClient.PostAsync(
                    $"/api/v1/saved-listings/{Guid.NewGuid()}", content: null)).StatusCode);

            var savedBySaver = await saverClient.GetAsync("/api/v1/users/me/saved-listings?page=1&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, savedBySaver.StatusCode);
            using (var json = JsonDocument.Parse(await savedBySaver.Content.ReadAsStringAsync()))
            {
                Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
                Assert.Equal(
                    matchingId,
                    json.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
            }

            var savedByOther = await otherClient.GetAsync("/api/v1/users/me/saved-listings");
            Assert.Equal(HttpStatusCode.OK, savedByOther.StatusCode);
            using (var json = JsonDocument.Parse(await savedByOther.Content.ReadAsStringAsync()))
            {
                Assert.Equal(0, json.RootElement.GetProperty("totalCount").GetInt32());
            }

            Assert.Equal(HttpStatusCode.OK, (await ChangeStatusAsync(ownerClient, matchingId, "Paused")).StatusCode);
            var hiddenSavedListing = await saverClient.GetAsync("/api/v1/users/me/saved-listings");
            using (var json = JsonDocument.Parse(await hiddenSavedListing.Content.ReadAsStringAsync()))
            {
                Assert.Equal(0, json.RootElement.GetProperty("totalCount").GetInt32());
            }
            Assert.Equal(
                HttpStatusCode.NotFound,
                (await saverClient.PostAsync(
                    $"/api/v1/saved-listings/{matchingId}", content: null)).StatusCode);
            Assert.Equal(
                HttpStatusCode.NoContent,
                (await saverClient.DeleteAsync($"/api/v1/saved-listings/{matchingId}")).StatusCode);
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, ownerId);
            await AccountApiTests.DeleteUserAsync(factory, saverId);
            await AccountApiTests.DeleteUserAsync(factory, otherId);
        }
    }

    [Fact]
    public async Task Publishing_a_listing_notifies_matching_users_and_removal_notifies_its_owner()
    {
        using var factory = new AccountApiFactory();
        using var ownerClient = factory.CreateClient();
        using var interestedClient = factory.CreateClient();
        var ownerEmail = $"listing-notification-owner-{Guid.NewGuid():N}@example.test";
        var interestedEmail = $"listing-notification-interested-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var ownerId = Guid.Empty;
        var interestedId = Guid.Empty;

        try
        {
            var owner = await RegisterAndLoginAsync(factory, ownerClient, ownerEmail, password);
            ownerId = owner.UserId;
            ownerClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", owner.AccessToken);
            var interested = await RegisterAndLoginAsync(factory, interestedClient, interestedEmail, password);
            interestedId = interested.UserId;
            interestedClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", interested.AccessToken);

            Guid modelId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                modelId = database.DeviceModels.Select(model => model.Id).First();
                await AddSubscriptionUsingPlanAsync(database, ownerId);
                await AddSubscriptionUsingPlanAsync(database, interestedId);
                await database.SaveChangesAsync();
            }

            var interestedDraft = await interestedClient.PostAsJsonAsync("/api/v1/listings", new
            {
                deviceModelId = modelId,
                intent = "SwapOnly",
                condition = "Good",
                networkStatus = "Unlocked",
                description = "Interested in this catalogue model.",
                state = "Lagos",
                city = "Ikeja",
                swapPreferences = new[] { new { desiredModelId = modelId } }
            });
            Assert.Equal(HttpStatusCode.Created, interestedDraft.StatusCode);
            using var interestedJson = JsonDocument.Parse(await interestedDraft.Content.ReadAsStringAsync());
            var interestedListingId = interestedJson.RootElement.GetProperty("id").GetGuid();
            var interestedPublish = await ChangeStatusAsync(interestedClient, interestedListingId, "Active");
            Assert.True(
                interestedPublish.StatusCode == HttpStatusCode.OK,
                await interestedPublish.Content.ReadAsStringAsync());

            var ownerListingId = await CreateAndPublishAsync(
                ownerClient,
                modelId,
                $"phase10-match-{Guid.NewGuid():N}",
                "SwapOrSell",
                "Good",
                "128 GB",
                null,
                "Lagos",
                "Ikeja");

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == ownerId
                    && notification.Type == NotificationType.ListingPublished));
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == interestedId
                    && notification.Type == NotificationType.PotentialMatch));
            }

            using (var scope = factory.Services.CreateScope())
            {
                var listingService = scope.ServiceProvider.GetRequiredService<IListingService>();
                var suspension = await listingService.SuspendAsync(ownerListingId, CancellationToken.None);
                Assert.Equal(ListingOperationStatus.Succeeded, suspension.Status);
            }
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == ownerId
                    && notification.Type == NotificationType.ListingSuspended));
            }

            Assert.Equal(
                HttpStatusCode.NoContent,
                (await ownerClient.DeleteAsync($"/api/v1/listings/{ownerListingId}")).StatusCode);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == ownerId
                    && notification.Type == NotificationType.ListingRemoved));
            }
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, ownerId);
            await AccountApiTests.DeleteUserAsync(factory, interestedId);
        }
    }

    private static async Task<Guid> CreateAndPublishAsync(
        HttpClient client,
        Guid modelId,
        string description,
        string intent,
        string condition,
        string storage,
        long? askingPriceKobo,
        string state,
        string city)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/listings",
            CreateListingRequest(
                modelId,
                description,
                intent,
                condition,
                storage,
                askingPriceKobo,
                state,
                city));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var listingId = json.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await ChangeStatusAsync(client, listingId, "Active")).StatusCode);
        return listingId;
    }

    private static async Task<Guid> CreateDraftAsync(
        HttpClient client,
        Guid modelId,
        string description,
        string intent = "SwapOrSell",
        string condition = "Good",
        string? storage = null,
        long? askingPriceKobo = null,
        string state = "Lagos",
        string city = "Lagos")
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/listings",
            CreateListingRequest(modelId, description, intent, condition, storage, askingPriceKobo, state, city));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Draft", json.RootElement.GetProperty("status").GetString());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static object CreateListingRequest(
        Guid modelId,
        string description,
        string intent = "SwapOrSell",
        string condition = "Good",
        string? storage = null,
        long? askingPriceKobo = null,
        string state = "Lagos",
        string city = "Lagos") =>
        new
        {
            deviceModelId = modelId,
            intent,
            condition,
            storage,
            askingPriceKobo,
            networkStatus = "Unlocked",
            description,
            state,
            city,
            swapPreferences = Array.Empty<object>()
        };

    private static Task<HttpResponseMessage> ChangeStatusAsync(
        HttpClient client,
        Guid listingId,
        string status) =>
        client.PatchAsJsonAsync(
            $"/api/v1/listings/{listingId}/status",
            new { status });

    private static async Task<(Guid UserId, string AccessToken)> RegisterAndLoginAsync(
        AccountApiFactory factory,
        HttpClient client,
        string email,
        string password)
    {
        var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            displayName = "Listing Test",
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

    private static async Task<DateTimeOffset> AddActiveSubscriptionAsync(
        AccountApiFactory factory,
        Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var plan = new SubscriptionPlan($"listing-test-{Guid.NewGuid():N}", 0);
        var subscription = new Subscription(userId, plan.Id, SubscriptionStatus.Pending);
        var startsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        var endsAt = DateTimeOffset.UtcNow.AddDays(30);
        subscription.Activate(startsAt, endsAt);
        database.SubscriptionPlans.Add(plan);
        database.Subscriptions.Add(subscription);
        await database.SaveChangesAsync();
        return endsAt;
    }

    private static async Task AddSubscriptionUsingPlanAsync(AppDbContext database, Guid userId)
    {
        var planId = await database.SubscriptionPlans
            .Select(plan => plan.Id)
            .FirstAsync();
        var subscription = new Subscription(userId, planId, SubscriptionStatus.Pending);
        subscription.Activate(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30));
        database.Subscriptions.Add(subscription);
    }
}
