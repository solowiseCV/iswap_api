using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Subscriptions;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class SubscriptionApiTests
{
    [Fact]
    public async Task Paystack_payments_webhooks_renewal_and_expiry_are_verified_and_idempotent()
    {
        var gateway = new FakePaystackGateway();
        using var factory = new AccountApiFactory(paystackGateway: gateway);
        using var client = factory.CreateClient();
        Guid userId = Guid.Empty;

        try
        {
            var userEmail = $"subscription-{Guid.NewGuid():N}@example.test";
            userId = await CreateAuthenticatedUserAsync(factory, client, userEmail);

            var plansResponse = await client.GetAsync("/api/v1/subscriptions/plans");
            Assert.Equal(HttpStatusCode.OK, plansResponse.StatusCode);
            var plans = await plansResponse.Content.ReadFromJsonAsync<SubscriptionPlanResponse[]>();
            var plan = Assert.Single(plans!, item => item.Name == "iSwaps 30-day subscription");
            Assert.Equal(150_000L, plan.AmountKobo);
            Assert.Equal("NGN", plan.Currency);
            Assert.Equal(30, plan.DurationDays);

            var failedAttemptResponse = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/initialize",
                new { planId = plan.Id, consentToAutoRenew = true });
            Assert.Equal(HttpStatusCode.OK, failedAttemptResponse.StatusCode);
            var failedAttempt = await failedAttemptResponse.Content
                .ReadFromJsonAsync<InitializeSubscriptionResponse>();
            Assert.NotNull(failedAttempt);
            gateway.SetTransaction(new PaystackTransactionResult(
                failedAttempt.Reference,
                "failed",
                plan.AmountKobo,
                "NGN",
                "tx-failed",
                userEmail,
                null));
            var failedPayment = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/verify",
                new { reference = failedAttempt.Reference });
            Assert.Equal(HttpStatusCode.Conflict, failedPayment.StatusCode);
            Assert.Equal(0, await GetSubscriptionCountAsync(factory, userId, SubscriptionStatus.Active));
            Assert.Equal(1, await GetSubscriptionCountAsync(factory, userId, SubscriptionStatus.Cancelled));

            var initialize = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/initialize",
                new { planId = plan.Id, consentToAutoRenew = true });
            Assert.Equal(HttpStatusCode.OK, initialize.StatusCode);
            var payment = await initialize.Content.ReadFromJsonAsync<InitializeSubscriptionResponse>();
            Assert.NotNull(payment);
            Assert.Equal("https://checkout.paystack.test/authorize", payment.AuthorizationUrl);
            Assert.True(gateway.LastInitializationEnabledAutoRenew);

            var currentBeforePayment = await client.GetAsync("/api/v1/subscriptions/me");
            Assert.Equal(HttpStatusCode.NotFound, currentBeforePayment.StatusCode);

            gateway.SetTransaction(new PaystackTransactionResult(
                payment.Reference,
                "success",
                plan.AmountKobo - 1,
                "NGN",
                "tx-initial",
                userEmail,
                DateTimeOffset.UtcNow));
            var mismatch = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/verify",
                new { reference = payment.Reference });
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
            Assert.Equal(0, await GetSubscriptionCountAsync(factory, userId, SubscriptionStatus.Active));

            gateway.SetTransaction(new PaystackTransactionResult(
                payment.Reference,
                "success",
                plan.AmountKobo,
                "NGN",
                "tx-initial",
                userEmail,
                DateTimeOffset.UtcNow));
            var verify = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/verify",
                new { reference = payment.Reference });
            Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
            var verified = await verify.Content.ReadFromJsonAsync<VerifySubscriptionPaymentResponse>();
            Assert.NotNull(verified?.EndsAt);
            var initialEnd = verified.EndsAt.Value;
            Assert.Equal("Active", verified.Status);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.Single(database.Notifications.Where(notification =>
                    notification.UserId == userId
                    && notification.Type == NotificationType.SubscriptionActivated));
            }
            var repeatedVerify = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/verify",
                new { reference = payment.Reference });
            Assert.Equal(HttpStatusCode.OK, repeatedVerify.StatusCode);
            Assert.Equal(1, await CountNotificationsAsync(
                factory, userId, NotificationType.SubscriptionActivated));

            var subscriptionCode = $"SUB_test_{Guid.NewGuid():N}";
            gateway.ExpectedSubscriptionCode = subscriptionCode;
            var signedUp = await PostWebhookAsync(client, gateway, new
            {
                @event = "subscription.create",
                data = new
                {
                    subscription_code = subscriptionCode,
                    email_token = "provider-email-token",
                    customer = new { email = userEmail },
                    plan = new { plan_code = gateway.RecurringPlanCode }
                }
            });
            Assert.Equal(HttpStatusCode.OK, signedUp.StatusCode);
            Assert.Contains("\"event\":\"subscription.create\"", gateway.LastWebhookBody);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var webhook = await database.PaymentWebhookEvents.SingleOrDefaultAsync(
                    item => item.EventType == "subscription.create"
                        && item.EventReference == $"subscription.create:{subscriptionCode}");
                Assert.True(
                    webhook is not null,
                    $"Subscription event was ignored. Body: {gateway.LastWebhookBody}");
                var subscription = await database.Subscriptions.SingleAsync(
                    item => item.UserId == userId && item.Status == SubscriptionStatus.Active);
                Assert.True(
                    subscription.PaystackSubscriptionCode == subscriptionCode,
                    $"Subscription {subscription.Id} has status {subscription.Status}, auto-renew {subscription.AutoRenewEnabled}, and provider code '{subscription.PaystackSubscriptionCode}'.");
                Assert.NotEqual("provider-email-token", subscription.ProtectedPaystackEmailToken);
            }

            var renewalReference = $"renewal-{Guid.NewGuid():N}";
            gateway.SetTransaction(new PaystackTransactionResult(
                renewalReference,
                "success",
                plan.AmountKobo,
                "NGN",
                "tx-renewal",
                userEmail,
                DateTimeOffset.UtcNow));
            var invoice = new
            {
                @event = "invoice.payment_success",
                data = new
                {
                    id = 987654L,
                    transaction = new { reference = renewalReference },
                    subscription = new { subscription_code = subscriptionCode }
                }
            };
            Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(client, gateway, invoice)).StatusCode);
            var afterRenewal = await client.GetAsync("/api/v1/subscriptions/me");
            using var afterRenewalJson = JsonDocument.Parse(await afterRenewal.Content.ReadAsStringAsync());
            var renewedEnd = afterRenewalJson.RootElement.GetProperty("endsAt").GetDateTimeOffset();
            Assert.True(renewedEnd > initialEnd);
            Assert.Equal(HttpStatusCode.OK, (await PostWebhookAsync(client, gateway, invoice)).StatusCode);
            var afterDuplicate = await client.GetAsync("/api/v1/subscriptions/me");
            using var afterDuplicateJson = JsonDocument.Parse(await afterDuplicate.Content.ReadAsStringAsync());
            Assert.Equal(renewedEnd, afterDuplicateJson.RootElement.GetProperty("endsAt").GetDateTimeOffset());

            var cancelRenewal = await client.PostAsync(
                "/api/v1/subscriptions/cancel-renewal", content: null);
            Assert.Equal(HttpStatusCode.NoContent, cancelRenewal.StatusCode);
            Assert.Equal(1, gateway.DisableCount);
            var current = await client.GetAsync("/api/v1/subscriptions/me");
            using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync());
            Assert.False(currentJson.RootElement.GetProperty("autoRenewEnabled").GetBoolean());

            Guid modelId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                modelId = await database.DeviceModels.Select(model => model.Id).FirstAsync();
                var listing = new Listing(
                    userId,
                    modelId,
                    ListingIntent.SwapOrSell,
                    DeviceCondition.Good,
                    "128 GB",
                    null,
                    NetworkStatus.Unlocked,
                    null,
                    100_000,
                    "Subscription expiry integration test listing",
                    "Lagos",
                    "Ikeja");
                listing.ChangeStatus(ListingStatus.Active);
                listing.SetExpiry(DateTimeOffset.UtcNow.AddDays(1));
                database.Listings.Add(listing);

                var subscription = await database.Subscriptions.SingleAsync(
                    item => item.UserId == userId && item.Status == SubscriptionStatus.Active);
                subscription.Activate(DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow.AddDays(-1));
                database.Entry(listing).Property(item => item.ExpiresAt).CurrentValue =
                    DateTimeOffset.UtcNow.AddDays(-1);
                await database.SaveChangesAsync();

                var expiryService = scope.ServiceProvider.GetRequiredService<ISubscriptionService>();
                Assert.Equal(1, await expiryService.ExpireSubscriptionsAsync(CancellationToken.None));
                Assert.Equal(ListingStatus.InactiveSubscription, listing.Status);
                Assert.Equal(SubscriptionStatus.Expired, subscription.Status);
            }

            var newPayment = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/initialize",
                new { planId = plan.Id, consentToAutoRenew = false });
            Assert.Equal(HttpStatusCode.OK, newPayment.StatusCode);
            var newPaymentDetails = await newPayment.Content.ReadFromJsonAsync<InitializeSubscriptionResponse>();
            Assert.NotNull(newPaymentDetails);
            Assert.False(gateway.LastInitializationEnabledAutoRenew);
            gateway.SetTransaction(new PaystackTransactionResult(
                newPaymentDetails.Reference,
                "success",
                plan.AmountKobo,
                "NGN",
                "tx-renewed-manually",
                userEmail,
                DateTimeOffset.UtcNow));
            var renew = await client.PostAsJsonAsync(
                "/api/v1/subscriptions/verify",
                new { reference = newPaymentDetails.Reference });
            Assert.Equal(HttpStatusCode.OK, renew.StatusCode);
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var listing = await database.Listings.SingleAsync(item => item.OwnerId == userId);
                Assert.Equal(ListingStatus.Active, listing.Status);
                Assert.True(listing.ExpiresAt > DateTimeOffset.UtcNow);
            }
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, userId);
        }
    }

    [Fact]
    public async Task Paystack_webhook_rejects_an_invalid_signature()
    {
        var gateway = new FakePaystackGateway();
        using var factory = new AccountApiFactory(paystackGateway: gateway);
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/paystack")
        {
            Content = JsonContent.Create(new { @event = "charge.success", data = new { reference = "ref" } })
        };
        request.Headers.Add("x-paystack-signature", "invalid");

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<Guid> CreateAuthenticatedUserAsync(
        AccountApiFactory factory,
        HttpClient client,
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
        database.UserProfiles.Add(new UserProfile(user.Id, "Subscription Test"));
        await database.SaveChangesAsync();

        var tokenService = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var (accessToken, _) = tokenService.CreateAccessToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return user.Id;
    }

    private static async Task<int> GetSubscriptionCountAsync(
        AccountApiFactory factory,
        Guid userId,
        SubscriptionStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await database.Subscriptions.CountAsync(
            subscription => subscription.UserId == userId && subscription.Status == status);
    }

    private static async Task<int> CountNotificationsAsync(
        AccountApiFactory factory,
        Guid userId,
        NotificationType type)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await database.Notifications.CountAsync(
            notification => notification.UserId == userId && notification.Type == type);
    }

    private static async Task<HttpResponseMessage> PostWebhookAsync(
        HttpClient client,
        FakePaystackGateway gateway,
        object payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/paystack")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("x-paystack-signature", gateway.ValidSignature);
        return await client.SendAsync(request);
    }

    private sealed class FakePaystackGateway : IPaystackGateway
    {
        private readonly ConcurrentDictionary<string, PaystackTransactionResult> _transactions = new();

        public bool IsConfigured => true;
        public string? RecurringPlanCode => "PLN_test_iSwaps_30_day";
        public bool LastInitializationEnabledAutoRenew { get; private set; }
        public string LastWebhookBody { get; private set; } = string.Empty;
        public string ExpectedSubscriptionCode { get; set; } = "SUB_test";
        public int DisableCount { get; private set; }
        public string ValidSignature => "valid-test-signature";

        public Task<PaystackInitializationResult> InitializeAsync(
            string email,
            long amountKobo,
            string reference,
            string? callbackUrl,
            bool enableAutoRenew,
            CancellationToken cancellationToken)
        {
            LastInitializationEnabledAutoRenew = enableAutoRenew;
            return Task.FromResult(
                new PaystackInitializationResult("https://checkout.paystack.test/authorize"));
        }

        public Task<PaystackTransactionResult> VerifyAsync(
            string reference,
            CancellationToken cancellationToken) =>
            Task.FromResult(_transactions.TryGetValue(reference, out var transaction)
                ? transaction
                : throw new InvalidOperationException("No fake verification was configured."));

        public bool IsValidWebhookSignature(byte[] rawBody, string? signature)
        {
            LastWebhookBody = System.Text.Encoding.UTF8.GetString(rawBody);
            return signature == ValidSignature;
        }

        public Task DisableSubscriptionAsync(
            string subscriptionCode,
            string emailToken,
            CancellationToken cancellationToken)
        {
            Assert.Equal(ExpectedSubscriptionCode, subscriptionCode);
            Assert.Equal("provider-email-token", emailToken);
            DisableCount++;
            return Task.CompletedTask;
        }

        public void SetTransaction(PaystackTransactionResult transaction) =>
            _transactions[transaction.Reference] = transaction;
    }
}
