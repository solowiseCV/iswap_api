using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class DeviceCatalogueApiTests
{
    [Fact]
    public async Task Public_catalogue_searches_and_paginates_multiple_brands()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();

        var brandsResponse = await client.GetAsync("/api/v1/devices/brands?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, brandsResponse.StatusCode);
        using var brands = JsonDocument.Parse(await brandsResponse.Content.ReadAsStringAsync());
        Assert.Equal(2, brands.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(9, brands.RootElement.GetProperty("totalCount").GetInt32());

        var modelResponse = await client.GetAsync("/api/v1/devices/models?search=note&page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, modelResponse.StatusCode);
        using var models = JsonDocument.Parse(await modelResponse.Content.ReadAsStringAsync());
        var items = models.RootElement.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Contains(items.EnumerateArray(), item =>
            item.GetProperty("name").GetString() == "Redmi Note 13"
            && item.GetProperty("brandName").GetString() == "Xiaomi");
        Assert.Contains(items.EnumerateArray(), item =>
            item.GetProperty("name").GetString() == "Note 40"
            && item.GetProperty("brandName").GetString() == "Infinix");

        var invalidPageResponse = await client.GetAsync("/api/v1/devices/brands?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPageResponse.StatusCode);
        Assert.Equal("application/problem+json", invalidPageResponse.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Admin_can_manage_catalogue_and_review_suggestions_but_members_cannot()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        var email = $"catalogue-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var userId = Guid.Empty;
        var brandId = Guid.Empty;

        try
        {
            userId = await RegisterAndVerifyAsync(factory, client, email, password);

            var memberLogin = await LoginAsync(client, email, password);
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", memberLogin.AccessToken);
            var forbidden = await client.GetAsync("/api/v1/admin/device-brands");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            using (var scope = factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                Assert.NotNull(user);
                var result = await userManager.AddToRoleAsync(user, "Admin");
                Assert.True(result.Succeeded);
            }

            var adminLogin = await LoginAsync(client, email, password);
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);
            var unauthorized = await client.GetAsync("/api/v1/admin/device-brands");
            Assert.Equal(HttpStatusCode.OK, unauthorized.StatusCode);

            using (var noAuthClient = factory.CreateClient())
            {
                var noAuth = await noAuthClient.GetAsync("/api/v1/admin/device-brands");
                Assert.Equal(HttpStatusCode.Unauthorized, noAuth.StatusCode);
            }

            var createBrand = await client.PostAsJsonAsync(
                "/api/v1/admin/device-brands",
                new { name = "Testphone" });
            Assert.Equal(HttpStatusCode.Created, createBrand.StatusCode);
            Assert.NotNull(createBrand.Headers.Location);
            using var brandJson = JsonDocument.Parse(await createBrand.Content.ReadAsStringAsync());
            brandId = brandJson.RootElement.GetProperty("id").GetGuid();

            var duplicateBrand = await client.PostAsJsonAsync(
                "/api/v1/admin/device-brands",
                new { name = "TESTPHONE" });
            Assert.Equal(HttpStatusCode.Conflict, duplicateBrand.StatusCode);

            var createModel = await client.PostAsJsonAsync(
                "/api/v1/admin/device-models",
                new
                {
                    brandId,
                    name = "X Phone",
                    specifications = new Dictionary<string, string> { ["screen"] = "6.1 inch" }
                });
            Assert.Equal(HttpStatusCode.Created, createModel.StatusCode);
            Assert.NotNull(createModel.Headers.Location);
            using var modelJson = JsonDocument.Parse(await createModel.Content.ReadAsStringAsync());
            var modelId = modelJson.RootElement.GetProperty("id").GetGuid();

            var duplicateModel = await client.PostAsJsonAsync(
                "/api/v1/admin/device-models",
                new
                {
                    brandId,
                    name = "x-phone",
                    specifications = new Dictionary<string, string>()
                });
            Assert.Equal(HttpStatusCode.Conflict, duplicateModel.StatusCode);

            var invalidSpecifications = await client.PostAsJsonAsync(
                "/api/v1/admin/device-models",
                new
                {
                    brandId,
                    name = "Overspecified",
                    specifications = Enumerable.Range(0, 31)
                        .ToDictionary(index => $"spec-{index}", _ => "value")
                });
            Assert.Equal(HttpStatusCode.BadRequest, invalidSpecifications.StatusCode);

            var updateModel = await client.PutAsJsonAsync(
                $"/api/v1/admin/device-models/{modelId}",
                new
                {
                    brandId,
                    name = "X Phone Pro",
                    specifications = new Dictionary<string, string> { ["screen"] = "6.7 inch" }
                });
            Assert.Equal(HttpStatusCode.OK, updateModel.StatusCode);

            var deleteModel = await client.DeleteAsync($"/api/v1/admin/device-models/{modelId}");
            Assert.Equal(HttpStatusCode.NoContent, deleteModel.StatusCode);

            var firstSuggestion = await SubmitSuggestionAsync(client, brandId, "X Ultra");
            var ownSuggestion = await client.GetAsync($"/api/v1/devices/suggestions/{firstSuggestion}");
            Assert.Equal(HttpStatusCode.OK, ownSuggestion.StatusCode);
            var pendingSuggestions = await client.GetAsync(
                "/api/v1/admin/device-suggestions?status=Pending&page=1&pageSize=10");
            Assert.Equal(HttpStatusCode.OK, pendingSuggestions.StatusCode);

            var approve = await client.PostAsync(
                $"/api/v1/admin/device-suggestions/{firstSuggestion}/approve",
                content: null);
            Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
            using var approvedJson = JsonDocument.Parse(await approve.Content.ReadAsStringAsync());
            Assert.Equal("Approved", approvedJson.RootElement.GetProperty("status").GetString());
            var approvedModelId = approvedJson.RootElement.GetProperty("deviceModelId").GetGuid();

            var publicModel = await client.GetAsync($"/api/v1/devices/models/{approvedModelId}");
            Assert.Equal(HttpStatusCode.OK, publicModel.StatusCode);

            var secondSuggestion = await SubmitSuggestionAsync(client, brandId, "x ultra");
            var approveDuplicate = await client.PostAsync(
                $"/api/v1/admin/device-suggestions/{secondSuggestion}/approve",
                content: null);
            Assert.Equal(HttpStatusCode.OK, approveDuplicate.StatusCode);
            using var duplicateApprovalJson = JsonDocument.Parse(
                await approveDuplicate.Content.ReadAsStringAsync());
            Assert.Equal(
                approvedModelId,
                duplicateApprovalJson.RootElement.GetProperty("deviceModelId").GetGuid());

            var suggestionToReject = await SubmitSuggestionAsync(client, brandId, "X Mini");
            var reject = await client.PostAsync(
                $"/api/v1/admin/device-suggestions/{suggestionToReject}/reject",
                content: null);
            Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
            using var rejectedJson = JsonDocument.Parse(await reject.Content.ReadAsStringAsync());
            Assert.Equal("Rejected", rejectedJson.RootElement.GetProperty("status").GetString());

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Equal(
                    3,
                    await database.AdminAuditLogs.CountAsync(entry =>
                        entry.ActorUserId == userId && entry.TargetType == "DeviceModelSuggestion"));
            }

            var updateBrand = await client.PutAsJsonAsync(
                $"/api/v1/admin/device-brands/{brandId}",
                new { name = "Testphone Labs", isActive = true });
            Assert.Equal(HttpStatusCode.OK, updateBrand.StatusCode);

            var deleteReferencedBrand = await client.DeleteAsync(
                $"/api/v1/admin/device-brands/{brandId}");
            Assert.Equal(HttpStatusCode.Conflict, deleteReferencedBrand.StatusCode);
        }
        finally
        {
            await RemoveCatalogueDataAsync(factory, userId, brandId);
            await AccountApiTests.DeleteUserAsync(factory, userId);
        }
    }

    [Fact]
    public async Task Suggestion_owner_cannot_read_another_users_suggestion()
    {
        using var factory = new AccountApiFactory();
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var firstEmail = $"suggestion-owner-{Guid.NewGuid():N}@example.test";
        var secondEmail = $"suggestion-other-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var firstUserId = Guid.Empty;
        var secondUserId = Guid.Empty;
        Guid suggestionId = Guid.Empty;

        try
        {
            firstUserId = await RegisterAndVerifyAsync(factory, firstClient, firstEmail, password);
            secondUserId = await RegisterAndVerifyAsync(factory, secondClient, secondEmail, password);
            var firstLogin = await LoginAsync(firstClient, firstEmail, password);
            firstClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", firstLogin.AccessToken);

            var invalidSuggestion = await firstClient.PostAsJsonAsync(
                "/api/v1/devices/suggestions",
                new
                {
                    brandId = Guid.Parse("10000000-0000-0000-0000-000000000001"),
                    modelName = "!!!"
                });
            Assert.Equal(HttpStatusCode.BadRequest, invalidSuggestion.StatusCode);

            var suggestionResponse = await firstClient.PostAsJsonAsync(
                "/api/v1/devices/suggestions",
                new
                {
                    brandId = Guid.Parse("10000000-0000-0000-0000-000000000001"),
                    modelName = "Owner-only model"
                });
            Assert.Equal(HttpStatusCode.Created, suggestionResponse.StatusCode);
            using var suggestionJson = JsonDocument.Parse(
                await suggestionResponse.Content.ReadAsStringAsync());
            suggestionId = suggestionJson.RootElement.GetProperty("id").GetGuid();

            var secondLogin = await LoginAsync(secondClient, secondEmail, password);
            secondClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", secondLogin.AccessToken);
            var forbiddenRead = await secondClient.GetAsync(
                $"/api/v1/devices/suggestions/{suggestionId}");
            Assert.Equal(HttpStatusCode.NotFound, forbiddenRead.StatusCode);
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, firstUserId);
            await AccountApiTests.DeleteUserAsync(factory, secondUserId);
        }
    }

    private static async Task<Guid> RegisterAndVerifyAsync(
        AccountApiFactory factory,
        HttpClient client,
        string email,
        string password)
    {
        var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            displayName = "Catalogue Test",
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
        return userId;
    }

    private static async Task<TokenResponse> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);
        return tokens;
    }

    private static async Task<Guid> SubmitSuggestionAsync(HttpClient client, Guid brandId, string modelName)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/devices/suggestions",
            new { brandId, modelName });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task RemoveCatalogueDataAsync(
        AccountApiFactory factory,
        Guid userId,
        Guid brandId)
    {
        if (userId == Guid.Empty && brandId == Guid.Empty)
        {
            return;
        }

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (userId != Guid.Empty)
        {
            database.DeviceModelSuggestions.RemoveRange(
                database.DeviceModelSuggestions.Where(item => item.SuggestedByUserId == userId));
        }

        if (brandId != Guid.Empty)
        {
            database.DeviceModelSuggestions.RemoveRange(
                database.DeviceModelSuggestions.Where(item => item.BrandId == brandId));
            database.DeviceModels.RemoveRange(
                database.DeviceModels.Where(item => item.BrandId == brandId));
            database.DeviceBrands.RemoveRange(
                database.DeviceBrands.Where(item => item.Id == brandId));
        }

        await database.SaveChangesAsync();
    }

    private sealed record TokenResponse(
        Guid UserId,
        string Email,
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAt,
        string RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt);
}
