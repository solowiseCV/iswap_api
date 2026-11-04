using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class SwapMatchingApiTests
{
    [Fact]
    public async Task Preferences_are_owned_and_matches_classify_filter_deduplicate_and_paginate()
    {
        using var factory = new AccountApiFactory();
        using var ownerClient = factory.CreateClient();
        using var directClient = factory.CreateClient();
        using var potentialClient = factory.CreateClient();
        using var preferenceClient = factory.CreateClient();
        using var blockedClient = factory.CreateClient();
        var users = new List<(HttpClient Client, Guid UserId)>();
        Guid planId = Guid.Empty;

        try
        {
            var ownerId = await CreateAuthenticatedUserAsync(factory, ownerClient);
            users.Add((ownerClient, ownerId));
            var directUserId = await CreateAuthenticatedUserAsync(factory, directClient);
            users.Add((directClient, directUserId));
            var potentialUserId = await CreateAuthenticatedUserAsync(factory, potentialClient);
            users.Add((potentialClient, potentialUserId));
            var preferenceUserId = await CreateAuthenticatedUserAsync(factory, preferenceClient);
            users.Add((preferenceClient, preferenceUserId));
            var blockedUserId = await CreateAuthenticatedUserAsync(factory, blockedClient);
            users.Add((blockedClient, blockedUserId));

            Guid appleModelId;
            Guid appleBrandId;
            Guid samsungModelId;
            Guid samsungBrandId;
            Guid googleModelId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var deviceModels = (
                    from model in database.DeviceModels
                    join brand in database.DeviceBrands on model.BrandId equals brand.Id
                    where brand.Name == "Apple" || brand.Name == "Samsung" || brand.Name == "Google"
                    select new { model.Id, model.BrandId, brand.Name }).ToArray();
                var apple = Assert.Single(deviceModels, model => model.Name == "Apple");
                var samsung = Assert.Single(deviceModels, model => model.Name == "Samsung");
                var google = Assert.Single(deviceModels, model => model.Name == "Google");
                appleModelId = apple.Id;
                appleBrandId = apple.BrandId;
                samsungModelId = samsung.Id;
                samsungBrandId = samsung.BrandId;
                googleModelId = google.Id;

                var plan = new SubscriptionPlan($"matching-test-{Guid.NewGuid():N}", 0);
                database.SubscriptionPlans.Add(plan);
                await database.SaveChangesAsync();
                planId = plan.Id;
            }

            foreach (var user in users)
            {
                await AddActiveSubscriptionAsync(factory, user.UserId, planId);
            }

            var ownerListingId = await CreateAndPublishAsync(ownerClient, appleModelId, "SwapOrSell");
            var invalidBrandModelPreference = await ownerClient.PostAsJsonAsync(
                $"/api/v1/listings/{ownerListingId}/preferences",
                new
                {
                    desiredBrandId = appleBrandId,
                    desiredModelId = samsungModelId
                });
            Assert.Equal(HttpStatusCode.BadRequest, invalidBrandModelPreference.StatusCode);

            var addPreference = await ownerClient.PostAsJsonAsync(
                $"/api/v1/listings/{ownerListingId}/preferences",
                new
                {
                    desiredModelId = samsungModelId,
                    storagePreference = "128 GB",
                    minimumCondition = "Good",
                    maximumAmountOwnerWillAddKobo = 600L,
                    amountOwnerExpectsToReceiveKobo = 5000L,
                    notes = "Original note"
                });
            Assert.True(
                addPreference.StatusCode == HttpStatusCode.Created,
                await addPreference.Content.ReadAsStringAsync());
            Assert.NotNull(addPreference.Headers.Location);
            using var preferenceJson = JsonDocument.Parse(await addPreference.Content.ReadAsStringAsync());
            var preferenceId = preferenceJson.RootElement.GetProperty("id").GetGuid();

            var updateForeignPreference = await directClient.PutAsJsonAsync(
                $"/api/v1/preferences/{preferenceId}",
                new
                {
                    desiredBrandId = samsungBrandId,
                    storagePreference = "128 GB"
                });
            Assert.Equal(HttpStatusCode.NotFound, updateForeignPreference.StatusCode);

            var updatePreference = await ownerClient.PutAsJsonAsync(
                $"/api/v1/preferences/{preferenceId}",
                new
                {
                    desiredModelId = samsungModelId,
                    storagePreference = "128 GB",
                    minimumCondition = "Good",
                    maximumAmountOwnerWillAddKobo = 600L,
                    amountOwnerExpectsToReceiveKobo = 5000L,
                    notes = "Updated note"
                });
            Assert.Equal(HttpStatusCode.OK, updatePreference.StatusCode);
            using (var updated = JsonDocument.Parse(await updatePreference.Content.ReadAsStringAsync()))
            {
                Assert.Equal("Updated note", updated.RootElement.GetProperty("notes").GetString());
            }

            var duplicateSourceListingId = await CreateAndPublishAsync(ownerClient, appleModelId, "SwapOrSell");
            var addDuplicateSourcePreference = await ownerClient.PostAsJsonAsync(
                $"/api/v1/listings/{duplicateSourceListingId}/preferences",
                new
                {
                    desiredModelId = samsungModelId,
                    storagePreference = "128 GB",
                    minimumCondition = "Good",
                    maximumAmountOwnerWillAddKobo = 600L,
                    amountOwnerExpectsToReceiveKobo = 5000L
                });
            Assert.Equal(HttpStatusCode.Created, addDuplicateSourcePreference.StatusCode);

            var directListingId = await CreateAndPublishAsync(
                directClient,
                samsungModelId,
                "SwapOnly",
                storage: "128 GB",
                condition: "Good",
                preferences:
                [
                    new
                    {
                        desiredModelId = appleModelId,
                        storagePreference = "128 GB",
                        minimumCondition = "Good",
                        maximumAmountOwnerWillAddKobo = 6000L,
                        amountOwnerExpectsToReceiveKobo = 500L
                    }
                ]);
            var potentialListingId = await CreateAndPublishAsync(
                potentialClient, samsungModelId, "SwapOrSell", storage: "128 GB");
            var reversePotentialListingId = await CreateAndPublishAsync(
                potentialClient,
                googleModelId,
                "SwapOrSell",
                preferences: [new { desiredModelId = appleModelId }]);
            var preferenceListingId = await CreateAndPublishAsync(
                preferenceClient,
                samsungModelId,
                "SwapOrSell",
                storage: "64 GB",
                condition: "Fair",
                preferences:
                [
                    new
                    {
                        desiredBrandId = appleBrandId,
                        storagePreference = "256 GB",
                        minimumCondition = "New",
                        maximumAmountOwnerWillAddKobo = 0L,
                        amountOwnerExpectsToReceiveKobo = 10000L
                    }
                ]);
            var blockedListingId = await CreateAndPublishAsync(
                blockedClient, samsungModelId, "SwapOrSell", storage: "128 GB");
            var sellOnlyListingId = await CreateAndPublishAsync(
                directClient,
                samsungModelId,
                "SellOnly",
                askingPriceKobo: 100000L,
                storage: "128 GB");

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                database.BlockedUsers.Add(new BlockedUser(blockedUserId, ownerId));
                await database.SaveChangesAsync();
            }

            var firstPage = await ownerClient.GetAsync("/api/v1/matches?page=1&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
            using var firstPageJson = JsonDocument.Parse(await firstPage.Content.ReadAsStringAsync());
            var firstPageItems = firstPageJson.RootElement.GetProperty("items");
            Assert.Equal(2, firstPageItems.GetArrayLength());
            Assert.Equal(4, firstPageJson.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(directListingId, firstPageItems[0].GetProperty("listingId").GetGuid());
            Assert.Equal("DirectMatch", firstPageItems[0].GetProperty("category").GetString());
            Assert.Equal(100, firstPageItems[0].GetProperty("compatibilityScore").GetInt32());
            Assert.Equal("PotentialMatch", firstPageItems[1].GetProperty("category").GetString());
            Assert.DoesNotContain(
                firstPageItems.EnumerateArray(),
                item => item.GetProperty("listingId").GetGuid() == sellOnlyListingId);

            var secondPage = await ownerClient.GetAsync("/api/v1/matches?page=2&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, secondPage.StatusCode);
            using var secondPageJson = JsonDocument.Parse(await secondPage.Content.ReadAsStringAsync());
            var secondPageItems = secondPageJson.RootElement.GetProperty("items");
            Assert.Equal(2, secondPageItems.GetArrayLength());
            Assert.Contains(
                secondPageItems.EnumerateArray(),
                item => item.GetProperty("listingId").GetGuid() == preferenceListingId
                    && item.GetProperty("category").GetString() == "PreferenceMatch");
            Assert.Contains(
                firstPageItems.EnumerateArray().Concat(secondPageItems.EnumerateArray()),
                item => item.GetProperty("listingId").GetGuid() == potentialListingId
                    && item.GetProperty("category").GetString() == "PotentialMatch");

            var directListing = await directClient.GetAsync($"/api/v1/listings/{directListingId}");
            Assert.Equal(HttpStatusCode.OK, directListing.StatusCode);
            using var directListingJson = JsonDocument.Parse(await directListing.Content.ReadAsStringAsync());
            var directPreferenceId = directListingJson.RootElement
                .GetProperty("swapPreferences")[0]
                .GetProperty("id")
                .GetGuid();
            var deleteLastActiveSwapOnlyPreference = await directClient.DeleteAsync(
                $"/api/v1/preferences/{directPreferenceId}");
            Assert.Equal(HttpStatusCode.Conflict, deleteLastActiveSwapOnlyPreference.StatusCode);

            var listingMatches = await ownerClient.GetAsync(
                $"/api/v1/listings/{ownerListingId}/matches?pageSize=100");
            Assert.Equal(HttpStatusCode.OK, listingMatches.StatusCode);
            using var listingMatchesJson = JsonDocument.Parse(await listingMatches.Content.ReadAsStringAsync());
            Assert.Equal(4, listingMatchesJson.RootElement.GetProperty("totalCount").GetInt32());
            var matchedIds = listingMatchesJson.RootElement.GetProperty("items")
                .EnumerateArray()
                .Select(item => item.GetProperty("listingId").GetGuid())
                .ToArray();
            Assert.Equal(4, matchedIds.Distinct().Count());
            Assert.Contains(
                listingMatchesJson.RootElement.GetProperty("items").EnumerateArray(),
                item => item.GetProperty("listingId").GetGuid() == reversePotentialListingId
                    && item.GetProperty("category").GetString() == "PotentialMatch");
            Assert.DoesNotContain(blockedListingId, matchedIds);

            var deletePreference = await ownerClient.DeleteAsync($"/api/v1/preferences/{preferenceId}");
            Assert.Equal(HttpStatusCode.NoContent, deletePreference.StatusCode);
            var foreignListingMatches = await directClient.GetAsync(
                $"/api/v1/listings/{ownerListingId}/matches");
            Assert.Equal(HttpStatusCode.NotFound, foreignListingMatches.StatusCode);
        }
        finally
        {
            foreach (var user in users)
            {
                await AccountApiTests.DeleteUserAsync(factory, user.UserId);
            }

            if (planId != Guid.Empty)
            {
                using var scope = factory.Services.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var plan = await database.SubscriptionPlans.FindAsync(planId);
                if (plan is not null)
                {
                    database.SubscriptionPlans.Remove(plan);
                    await database.SaveChangesAsync();
                }
            }
        }
    }

    private static async Task<Guid> CreateAuthenticatedUserAsync(
        AccountApiFactory factory,
        HttpClient client)
    {
        var email = $"matching-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(user, password);
        Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(error => error.Description)));
        database.UserProfiles.Add(new UserProfile(user.Id, "Matching Test"));
        await database.SaveChangesAsync();

        var tokenService = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var (accessToken, _) = tokenService.CreateAccessToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return user.Id;
    }

    private static async Task<Guid> CreateAndPublishAsync(
        HttpClient client,
        Guid modelId,
        string intent,
        string storage = "128 GB",
        string condition = "Good",
        long? askingPriceKobo = null,
        object[]? preferences = null)
    {
        var create = await client.PostAsJsonAsync("/api/v1/listings", new
        {
            deviceModelId = modelId,
            intent,
            condition,
            storage,
            networkStatus = "Unlocked",
            askingPriceKobo,
            description = $"Matching test listing {Guid.NewGuid():N}",
            state = "Lagos",
            city = "Ikeja",
            swapPreferences = preferences ?? []
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var listingJson = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var listingId = listingJson.RootElement.GetProperty("id").GetGuid();

        var publish = await client.PatchAsJsonAsync(
            $"/api/v1/listings/{listingId}/status",
            new { status = "Active" });
        Assert.Equal(HttpStatusCode.OK, publish.StatusCode);
        return listingId;
    }

    private static async Task AddActiveSubscriptionAsync(
        AccountApiFactory factory,
        Guid userId,
        Guid planId)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var subscription = new Subscription(userId, planId, SubscriptionStatus.Pending);
        subscription.Activate(
            DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddDays(30));
        database.Subscriptions.Add(subscription);
        await database.SaveChangesAsync();
    }
}
