using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ISwaps.Infrastructure.Subscriptions;
using Microsoft.Extensions.Configuration;

namespace ISwaps.Application.Tests;

public sealed class PaystackGatewayTests
{
    [Fact]
    public async Task Gateway_initializes_verifies_and_disables_paystack_subscriptions()
    {
        var responses = new Queue<string>(
        [
            """{"status":true,"message":"Initialized","data":{"authorization_url":"https://checkout.test","access_code":"access"}}""",
            """{"status":true,"message":"Verified","data":{"id":991,"status":"success","reference":"ISWAP-reference","amount":150000,"currency":"NGN","paid_at":"2026-11-03T08:00:00Z","customer":{"email":"buyer@example.test"}}}""",
            """{"status":true,"message":"Disabled","data":{}}"""
        ]);
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.RequestUri?.AbsolutePath == "/transaction/initialize")
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                return Task.FromResult(JsonResponse(responses.Dequeue()));
            }

            if (request.RequestUri?.AbsolutePath == "/transaction/verify/ISWAP-reference")
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                return Task.FromResult(JsonResponse(responses.Dequeue()));
            }

            if (request.RequestUri?.AbsolutePath == "/subscription/disable")
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                return Task.FromResult(JsonResponse(responses.Dequeue()));
            }

            throw new InvalidOperationException($"Unexpected Paystack request: {request.RequestUri}");
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PAYSTACK_SECRET_KEY"] = "sk_test_only",
                ["PAYSTACK_PLAN_CODE"] = "PLN_test_monthly"
            })
            .Build();
        using var httpClient = new HttpClient(handler);
        var gateway = new PaystackGateway(httpClient, configuration);

        var initialization = await gateway.InitializeAsync(
            "buyer@example.test",
            150_000,
            "ISWAP-reference",
            "https://app.example.test/payment/return",
            true,
            CancellationToken.None);
        Assert.Equal("https://checkout.test", initialization.AuthorizationUrl);
        var verified = await gateway.VerifyAsync("ISWAP-reference", CancellationToken.None);
        Assert.Equal(150_000, verified.AmountKobo);
        Assert.Equal("buyer@example.test", verified.CustomerEmail);

        await gateway.DisableSubscriptionAsync("SUB_test", "protected-token", CancellationToken.None);
        Assert.Empty(responses);
    }

    [Fact]
    public void Webhook_signature_uses_paystack_hmac_sha512_and_fixed_time_comparison()
    {
        const string secret = "sk_test_webhook_secret";
        const string body = "{\"event\":\"charge.success\",\"data\":{\"id\":123}}";
        var expectedSignature = Convert.ToHexString(HMACSHA512.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(body)));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PAYSTACK_SECRET_KEY"] = secret
            })
            .Build();
        var gateway = new PaystackGateway(new HttpClient(), configuration);

        var bodyBytes = Encoding.UTF8.GetBytes(body);
        Assert.True(gateway.IsValidWebhookSignature(bodyBytes, expectedSignature.ToLowerInvariant()));
        Assert.False(
            gateway.IsValidWebhookSignature(Encoding.UTF8.GetBytes(body + " "), expectedSignature));
        Assert.False(gateway.IsValidWebhookSignature(bodyBytes, "invalid"));

        var unmodifiedBytes = new byte[] { 0x7B, 0xFF, 0x7D };
        var rawBytesSignature = Convert.ToHexString(HMACSHA512.HashData(
            Encoding.UTF8.GetBytes(secret),
            unmodifiedBytes));
        Assert.True(gateway.IsValidWebhookSignature(unmodifiedBytes, rawBytesSignature));
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
