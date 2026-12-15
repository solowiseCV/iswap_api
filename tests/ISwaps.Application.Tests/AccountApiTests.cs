using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class AccountApiTests
{
    [Fact]
    public async Task Invalid_controller_request_returns_validation_problem_details()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = "not-an-email",
            displayName = "Test User",
            password = "Strong-Password-123!"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(StatusCodes.Status400BadRequest, problem.RootElement.GetProperty("status").GetInt32());
        Assert.True(problem.RootElement.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task Responses_include_correlation_and_security_headers_and_cors_is_origin_scoped()
    {
        using var factory = new AccountApiFactory(corsAllowedOrigins: "https://client.example");
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/register");
        request.Headers.Add("Origin", "https://client.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            "https://client.example",
            response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(string.IsNullOrWhiteSpace(
            response.Headers.GetValues("X-Correlation-ID").Single()));
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Swagger_documents_controller_routes_and_authorization()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/auth/register", out _));
        Assert.True(paths.TryGetProperty("/api/v1/users/me", out var currentProfile));
        Assert.True(currentProfile.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/users/{id}", out var publicProfile));
        Assert.False(publicProfile.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/devices/brands", out var publicBrands));
        Assert.False(publicBrands.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/devices/suggestions", out var suggestions));
        Assert.True(suggestions.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/device-brands", out var adminBrands));
        Assert.True(adminBrands.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/device-suggestions/{id}/approve", out var review));
        Assert.True(review.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/listings/{listingId}/preferences", out var listingPreferences));
        Assert.True(listingPreferences.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/preferences/{id}", out var preference));
        Assert.True(preference.GetProperty("put").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/matches", out var matches));
        Assert.True(matches.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/listings/{listingId}/matches", out var listingMatches));
        Assert.True(listingMatches.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/listings/search", out var listingSearch));
        Assert.False(listingSearch.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/saved-listings/{listingId}", out var savedListing));
        Assert.True(savedListing.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(savedListing.GetProperty("delete").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/users/me/saved-listings", out var mySavedListings));
        Assert.True(mySavedListings.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/notifications", out var notifications));
        Assert.True(notifications.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/notifications/{id}/read", out var notificationRead));
        Assert.True(notificationRead.GetProperty("patch").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/notifications/read-all", out var notificationReadAll));
        Assert.True(notificationReadAll.GetProperty("patch").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions/plans", out var plans));
        Assert.False(plans.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions/me", out var currentSubscription));
        Assert.True(currentSubscription.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions/initialize", out var initializeSubscription));
        Assert.True(initializeSubscription.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions/verify", out var verifySubscription));
        Assert.True(verifySubscription.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/subscriptions/cancel-renewal", out var cancelRenewal));
        Assert.True(cancelRenewal.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/webhooks/paystack", out var paystackWebhook));
        Assert.False(paystackWebhook.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/conversations", out var conversations));
        Assert.True(conversations.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(conversations.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/conversations/{id}/messages", out var messages));
        Assert.True(messages.GetProperty("get").TryGetProperty("security", out _));
        Assert.True(messages.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/conversations/{id}/read", out var read));
        Assert.True(read.GetProperty("patch").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/conversations/{id}/report", out var report));
        Assert.True(report.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.TryGetProperty("/api/v1/users/{userId}/block", out var block));
        Assert.True(block.GetProperty("post").TryGetProperty("security", out _));
        Assert.True(block.GetProperty("delete").TryGetProperty("security", out _));
    }

    [Fact]
    public async Task Registration_login_refresh_reuse_and_profile_privacy_work()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        var email = $"phase3-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        Guid userId = Guid.Empty;

        try
        {
            var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
            {
                email,
                displayName = "Test User",
                password,
                phoneNumber = "+2348000000000"
            });
            Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
            using var registrationJson = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
            userId = registrationJson.RootElement.GetProperty("userId").GetGuid();

            var unverifiedLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
            Assert.Equal(HttpStatusCode.Forbidden, unverifiedLogin.StatusCode);

            var verificationCode = factory.EmailSender.GetLatestToken(email, "verification");
            Assert.Matches("^[0-9]{6}$", verificationCode);

            var invalidVerification = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new
            {
                email,
                code = verificationCode == "000000" ? "000001" : "000000"
            });
            Assert.Equal(HttpStatusCode.BadRequest, invalidVerification.StatusCode);

            var verify = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new
            {
                email,
                code = verificationCode
            });
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);

            var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var initial = await login.Content.ReadFromJsonAsync<TokenResponse>();
            Assert.NotNull(initial);
            Assert.True(initial.AccessTokenExpiresAt < initial.RefreshTokenExpiresAt);

            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var tokenHashes = database.RefreshTokens
                    .Where(token => token.UserId == userId)
                    .Select(token => token.TokenHash)
                    .ToArray();
                Assert.Contains(tokenHashes, hash => hash.Length == 64);
                Assert.DoesNotContain(tokenHashes, hash => hash == initial.RefreshToken);
            }

            using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
            profileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", initial.AccessToken);
            var profileResponse = await client.SendAsync(profileRequest);
            Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);
            using var profileJson = JsonDocument.Parse(await profileResponse.Content.ReadAsStringAsync());
            Assert.Equal(email, profileJson.RootElement.GetProperty("email").GetString());
            Assert.Equal("+2348000000000", profileJson.RootElement.GetProperty("phoneNumber").GetString());

            using (var scope = factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                Assert.NotNull(user);
                user.IsDisabled = true;
                await userManager.UpdateAsync(user);
            }

            using (var disabledProfileRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me"))
            {
                disabledProfileRequest.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", initial.AccessToken);
                var disabledResponse = await client.SendAsync(disabledProfileRequest);
                Assert.Equal(HttpStatusCode.Unauthorized, disabledResponse.StatusCode);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                Assert.NotNull(user);
                user.IsDisabled = false;
                await userManager.UpdateAsync(user);
            }

            var publicResponse = await client.GetAsync($"/api/v1/users/{userId}");
            Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
            var publicJson = await publicResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain(email, publicJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("phoneNumber", publicJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("+2348000000000", publicJson, StringComparison.Ordinal);

            var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh", new
            {
                refreshToken = initial.RefreshToken
            });
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            var rotated = await refresh.Content.ReadFromJsonAsync<TokenResponse>();
            Assert.NotNull(rotated);
            Assert.NotEqual(initial.RefreshToken, rotated.RefreshToken);

            var replay = await client.PostAsJsonAsync("/api/v1/auth/refresh", new
            {
                refreshToken = initial.RefreshToken
            });
            Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

            var familyRevoked = await client.PostAsJsonAsync("/api/v1/auth/refresh", new
            {
                refreshToken = rotated.RefreshToken
            });
            Assert.Equal(HttpStatusCode.Unauthorized, familyRevoked.StatusCode);
        }
        finally
        {
            await DeleteUserAsync(factory, userId);
        }
    }

    [Fact]
    public async Task Login_is_rate_limited_by_client_ip()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        HttpResponseMessage? lastResponse = null;

        for (var attempt = 0; attempt < 11; attempt++)
        {
            lastResponse?.Dispose();
            lastResponse = await client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email = "unknown@example.test",
                password = "Wrong-Password-123!"
            });
        }

        using (lastResponse)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, lastResponse!.StatusCode);
            Assert.Equal(
                "application/problem+json",
                lastResponse.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task Repeated_failed_passwords_lock_account()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        var email = $"phase3-lockout-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        Guid userId = Guid.Empty;

        try
        {
            var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
            {
                email,
                displayName = "Lockout User",
                password
            });
            Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
            using var registrationJson = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
            userId = registrationJson.RootElement.GetProperty("userId").GetGuid();

            var verify = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new
            {
                email,
                code = factory.EmailSender.GetLatestToken(email, "verification")
            });
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);

            for (var attempt = 0; attempt < 5; attempt++)
            {
                var invalidLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new
                {
                    email,
                    password = "Incorrect-Password-123!"
                });
                Assert.Equal(HttpStatusCode.Unauthorized, invalidLogin.StatusCode);
            }

            var lockedLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
            Assert.Equal(HttpStatusCode.Unauthorized, lockedLogin.StatusCode);
        }
        finally
        {
            await DeleteUserAsync(factory, userId);
        }
    }

    [Fact]
    public async Task Password_reset_changes_credentials_and_unknown_email_is_not_disclosed()
    {
        using var factory = new AccountApiFactory();
        using var client = factory.CreateClient();
        var email = $"phase3-reset-{Guid.NewGuid():N}@example.test";
        const string oldPassword = "Initial-Password-123!";
        const string newPassword = "Replacement-Password-456!";
        Guid userId = Guid.Empty;

        try
        {
            var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
            {
                email,
                displayName = "Reset User",
                password = oldPassword
            });
            Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
            using var registrationJson = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
            userId = registrationJson.RootElement.GetProperty("userId").GetGuid();

            var verify = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new
            {
                email,
                code = factory.EmailSender.GetLatestToken(email, "verification")
            });
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);

            var unknownEmail = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new
            {
                email = "not-registered@example.test"
            });
            var knownEmail = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
            Assert.Equal(unknownEmail.StatusCode, knownEmail.StatusCode);
            Assert.Equal(
                await unknownEmail.Content.ReadAsStringAsync(),
                await knownEmail.Content.ReadAsStringAsync());

            var reset = await client.PostAsJsonAsync("/api/v1/auth/reset-password", new
            {
                email,
                token = factory.EmailSender.GetLatestToken(email, "password-reset"),
                newPassword
            });
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

            var oldLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email,
                password = oldPassword
            });
            Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

            var newLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new
            {
                email,
                password = newPassword
            });
            Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        }
        finally
        {
            await DeleteUserAsync(factory, userId);
        }
    }

    internal static async Task DeleteUserAsync(AccountApiFactory factory, Guid userId)
    {
        if (userId == Guid.Empty)
        {
            return;
        }

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        database.AdminAuditLogs.RemoveRange(
            database.AdminAuditLogs.Where(entry => entry.ActorUserId == userId));
        database.BlockedUsers.RemoveRange(
            database.BlockedUsers.Where(block =>
                block.BlockerUserId == userId || block.BlockedUserId == userId));
        database.Listings.RemoveRange(database.Listings.Where(listing => listing.OwnerId == userId));
        database.PaymentTransactions.RemoveRange(
            database.PaymentTransactions.Where(payment => payment.UserId == userId));
        database.Subscriptions.RemoveRange(
            database.Subscriptions.Where(subscription => subscription.UserId == userId));
        database.RefreshTokens.RemoveRange(database.RefreshTokens.Where(token => token.UserId == userId));
        database.DeviceModelSuggestions.RemoveRange(
            database.DeviceModelSuggestions.Where(suggestion =>
                suggestion.SuggestedByUserId == userId || suggestion.ReviewedByUserId == userId));
        await database.SaveChangesAsync();

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null)
        {
            var result = await userManager.DeleteAsync(user);
            Assert.True(result.Succeeded);
        }
    }

    private sealed record TokenResponse(
        Guid UserId,
        string Email,
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAt,
        string RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt);
}
