using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class AdminModerationApiTests
{
    [Fact]
    public async Task Admin_routes_audit_moderation_and_reject_disabled_accounts()
    {
        using var factory = new AccountApiFactory();
        using var adminClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        var adminEmail = $"phase11-admin-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"phase11-member-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var adminId = Guid.Empty;
        var memberId = Guid.Empty;
        var reportId = Guid.Empty;
        var listingId = Guid.Empty;
        var planId = Guid.Empty;

        try
        {
            adminId = await RegisterAndVerifyAsync(factory, adminClient, adminEmail, password);
            memberId = await RegisterAndVerifyAsync(factory, memberClient, memberEmail, password);
            using (var scope = factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var admin = await userManager.FindByIdAsync(adminId.ToString());
                Assert.NotNull(admin);
                var roleResult = await userManager.AddToRoleAsync(admin, "Admin");
                Assert.True(roleResult.Succeeded);

                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var modelId = await database.DeviceModels.Select(model => model.Id).FirstAsync();
                var plan = new SubscriptionPlan($"phase11-plan-{Guid.NewGuid():N}", 250_000);
                database.SubscriptionPlans.Add(plan);
                planId = plan.Id;
                var subscription = new Subscription(memberId, planId, SubscriptionStatus.Pending);
                var subscriptionStart = DateTimeOffset.UtcNow;
                subscription.Activate(subscriptionStart, subscriptionStart.AddDays(30));
                database.Subscriptions.Add(subscription);
                var payment = new PaymentTransaction(
                    memberId, subscription.Id, 250_000, "NGN", $"phase11-payment-{Guid.NewGuid():N}");
                payment.MarkVerified($"phase11-transaction-{Guid.NewGuid():N}", DateTimeOffset.UtcNow);
                database.PaymentTransactions.Add(payment);
                var listing = new Listing(
                    memberId,
                    modelId,
                    ListingIntent.SellOnly,
                    DeviceCondition.Good,
                    null,
                    null,
                    NetworkStatus.Unlocked,
                    null,
                    150_000,
                    "Phase eleven moderation listing",
                    "Lagos",
                    "Ikeja");
                listing.ChangeStatus(ListingStatus.Active);
                listing.SetExpiry(DateTimeOffset.UtcNow.AddDays(5));
                database.Listings.Add(listing);
                var report = new Report(
                    memberId,
                    adminId,
                    listing.Id,
                    null,
                    null,
                    "Inappropriate listing",
                    "Please review this listing.");
                database.Reports.Add(report);
                await database.SaveChangesAsync();
                listingId = listing.Id;
                reportId = report.Id;
            }

            var memberLogin = await LoginAsync(memberClient, memberEmail, password);
            memberClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", memberLogin.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await memberClient.GetAsync("/api/v1/admin/dashboard")).StatusCode);

            var adminLogin = await LoginAsync(adminClient, adminEmail, password);
            adminClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);
            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/v1/admin/dashboard")).StatusCode);

            var users = await adminClient.GetAsync(
                $"/api/v1/admin/users?search={Uri.EscapeDataString(memberEmail)}");
            Assert.Equal(HttpStatusCode.OK, users.StatusCode);
            using (var usersJson = JsonDocument.Parse(await users.Content.ReadAsStringAsync()))
            {
                Assert.Equal(memberId, usersJson.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
            }

            var listingSearch = await adminClient.GetAsync(
                $"/api/v1/admin/listings?search={Uri.EscapeDataString("Phase eleven moderation listing")}");
            Assert.Equal(HttpStatusCode.OK, listingSearch.StatusCode);
            var suspendListing = await adminClient.PatchAsJsonAsync(
                $"/api/v1/admin/listings/{listingId}/status",
                new { action = "Suspend", reason = "Confirmed policy violation." });
            Assert.Equal(HttpStatusCode.OK, suspendListing.StatusCode);
            using (var listingJson = JsonDocument.Parse(await suspendListing.Content.ReadAsStringAsync()))
            {
                Assert.Equal("Suspended", listingJson.RootElement.GetProperty("status").GetString());
            }

            using (var anonymousClient = factory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.NotFound,
                    (await anonymousClient.GetAsync($"/api/v1/listings/{listingId}")).StatusCode);
            }

            var reports = await adminClient.GetAsync("/api/v1/admin/reports?status=Open");
            Assert.Equal(HttpStatusCode.OK, reports.StatusCode);
            var startReview = await adminClient.PatchAsJsonAsync(
                $"/api/v1/admin/reports/{reportId}",
                new { status = "UnderReview", reason = "Reviewing the reported content." });
            Assert.Equal(HttpStatusCode.OK, startReview.StatusCode);
            var resolveReport = await adminClient.PatchAsJsonAsync(
                $"/api/v1/admin/reports/{reportId}",
                new { status = "Resolved", reason = "The listing was moderated." });
            Assert.Equal(HttpStatusCode.OK, resolveReport.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,
                (await adminClient.PatchAsJsonAsync(
                    $"/api/v1/admin/reports/{reportId}",
                    new { status = "Dismissed", reason = "Attempt to change a closed report." })).StatusCode);

            var disableMember = await adminClient.PatchAsJsonAsync(
                $"/api/v1/admin/users/{memberId}/status",
                new { isDisabled = true, reason = "Repeated policy violations." });
            Assert.Equal(HttpStatusCode.OK, disableMember.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await memberClient.GetAsync("/api/v1/users/me")).StatusCode);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.All(
                    await database.RefreshTokens.Where(token => token.UserId == memberId).ToArrayAsync(),
                    token => Assert.NotNull(token.RevokedAt));
            }

            Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/v1/admin/payments")).StatusCode);
            Assert.Equal(HttpStatusCode.OK,
                (await adminClient.GetAsync("/api/v1/admin/subscriptions?status=Active")).StatusCode);

            var plans = await adminClient.GetAsync("/api/v1/admin/subscription-plans");
            Assert.Equal(HttpStatusCode.OK, plans.StatusCode);
            var updatePlan = await adminClient.PutAsJsonAsync(
                $"/api/v1/admin/subscription-plans/{planId}",
                new
                {
                    name = "Phase Eleven Adjusted Plan",
                    amountKobo = 300_000,
                    durationDays = 45,
                    isActive = true,
                    reason = "Admin test pricing update."
                });
            Assert.Equal(HttpStatusCode.OK, updatePlan.StatusCode);
            using (var planJson = JsonDocument.Parse(await updatePlan.Content.ReadAsStringAsync()))
            {
                Assert.Equal(300_000, planJson.RootElement.GetProperty("amountKobo").GetInt64());
                Assert.Equal(45, planJson.RootElement.GetProperty("durationDays").GetInt32());
            }

            var auditLogs = await adminClient.GetAsync("/api/v1/admin/audit-logs?pageSize=100");
            Assert.Equal(HttpStatusCode.OK, auditLogs.StatusCode);
            using (var auditJson = JsonDocument.Parse(await auditLogs.Content.ReadAsStringAsync()))
            {
                Assert.True(auditJson.RootElement.GetProperty("items").GetArrayLength() >= 5);
            }

            var swagger = await adminClient.GetAsync("/swagger/v1/swagger.json");
            Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
            using var swaggerJson = JsonDocument.Parse(await swagger.Content.ReadAsStringAsync());
            var paths = swaggerJson.RootElement.GetProperty("paths");
            Assert.True(paths.TryGetProperty("/api/v1/admin/users", out _));
            Assert.True(paths.TryGetProperty("/api/v1/admin/reports/{id}", out _));
            Assert.True(paths.TryGetProperty("/api/v1/admin/payments", out var payments));
            Assert.False(payments.TryGetProperty("put", out _));
            Assert.False(payments.TryGetProperty("patch", out _));
        }
        finally
        {
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var userIds = new[] { adminId, memberId };
                database.AdminAuditLogs.RemoveRange(database.AdminAuditLogs.Where(entry =>
                    userIds.Contains(entry.ActorUserId)
                    || (entry.TargetType == "User" && userIds.Contains(entry.TargetId))));
                database.Reports.RemoveRange(database.Reports.Where(report =>
                    userIds.Contains(report.ReporterUserId)
                    || (report.ReportedUserId.HasValue && userIds.Contains(report.ReportedUserId.Value))
                    || (report.ResolvedByUserId.HasValue && userIds.Contains(report.ResolvedByUserId.Value))));
                await database.SaveChangesAsync();
            }

            await AccountApiTests.DeleteUserAsync(factory, memberId);
            await AccountApiTests.DeleteUserAsync(factory, adminId);
            if (planId != Guid.Empty)
            {
                using var scope = factory.Services.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var plan = await database.SubscriptionPlans.FindAsync(planId);
                if (plan is not null
                    && !await database.Subscriptions.AnyAsync(subscription =>
                        subscription.SubscriptionPlanId == planId))
                {
                    database.SubscriptionPlans.Remove(plan);
                    await database.SaveChangesAsync();
                }
            }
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
            displayName = "Phase Eleven User",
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

    private static async Task<AuthenticatedToken> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return new AuthenticatedToken(json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private sealed record AuthenticatedToken(string AccessToken);
}
