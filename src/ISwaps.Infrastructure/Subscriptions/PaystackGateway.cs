using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ISwaps.Application.Abstractions.Subscriptions;
using Microsoft.Extensions.Configuration;

namespace ISwaps.Infrastructure.Subscriptions;

public sealed class PaystackGateway(
    HttpClient httpClient,
    IConfiguration configuration) : IPaystackGateway
{
    private const string ApiBaseUrl = "https://api.paystack.co/";
    private readonly string? _secretKey = configuration["PAYSTACK_SECRET_KEY"];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_secretKey);
    public string? RecurringPlanCode => configuration["PAYSTACK_PLAN_CODE"];

    public async Task<PaystackInitializationResult> InitializeAsync(
        string email,
        long amountKobo,
        string reference,
        string? callbackUrl,
        bool enableAutoRenew,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (enableAutoRenew && string.IsNullOrWhiteSpace(RecurringPlanCode))
        {
            throw new InvalidOperationException("The Paystack recurring plan code is not configured.");
        }

        using var request = CreateRequest(HttpMethod.Post, "transaction/initialize");
        var body = new Dictionary<string, object?>
        {
            ["email"] = email,
            ["amount"] = amountKobo,
            ["reference"] = reference
        };
        if (!string.IsNullOrWhiteSpace(callbackUrl))
        {
            body["callback_url"] = callbackUrl;
        }

        if (enableAutoRenew)
        {
            body["plan"] = RecurringPlanCode;
        }

        request.Content = JsonContent.Create(body);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var result = await ReadResponseAsync<PaystackInitializationResponse>(response, cancellationToken);
        if (string.IsNullOrWhiteSpace(result.Data?.AuthorizationUrl))
        {
            throw new InvalidOperationException("Paystack returned no authorization URL.");
        }

        return new PaystackInitializationResult(result.Data.AuthorizationUrl);
    }

    public async Task<PaystackTransactionResult> VerifyAsync(
        string reference,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var request = CreateRequest(
            HttpMethod.Get,
            $"transaction/verify/{Uri.EscapeDataString(reference)}");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var result = await ReadResponseAsync<PaystackTransactionResponse>(response, cancellationToken);
        var data = result.Data
            ?? throw new InvalidOperationException("Paystack returned no transaction verification data.");
        if (string.IsNullOrWhiteSpace(data.Reference)
            || string.IsNullOrWhiteSpace(data.Status)
            || string.IsNullOrWhiteSpace(data.Currency)
            || string.IsNullOrWhiteSpace(data.Customer?.Email))
        {
            throw new InvalidOperationException("Paystack returned incomplete transaction verification data.");
        }

        return new PaystackTransactionResult(
            data.Reference,
            data.Status,
            data.Amount,
            data.Currency,
            data.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            data.Customer.Email,
            data.PaidAt);
    }

    public bool IsValidWebhookSignature(byte[] rawBody, string? signature)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var keyBytes = Encoding.UTF8.GetBytes(_secretKey!);
        var expected = Convert.ToHexString(HMACSHA512.HashData(keyBytes, rawBody));
        var providedBytes = Encoding.UTF8.GetBytes(signature.Trim().ToUpperInvariant());
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return providedBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }

    public async Task DisableSubscriptionAsync(
        string subscriptionCode,
        string emailToken,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        using var request = CreateRequest(HttpMethod.Post, "subscription/disable");
        request.Content = JsonContent.Create(new
        {
            code = subscriptionCode,
            token = emailToken
        });
        using var response = await httpClient.SendAsync(request, cancellationToken);
        _ = await ReadResponseAsync<JsonElement>(response, cancellationToken);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        EnsureConfigured();
        var request = new HttpRequestMessage(method, new Uri(new Uri(ApiBaseUrl), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _secretKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("Paystack is not configured.");
        }
    }

    private static async Task<PaystackEnvelope<TData>> ReadResponseAsync<TData>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Paystack returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<PaystackEnvelope<TData>>(
            cancellationToken: cancellationToken);
        if (result is null || !result.Status)
        {
            throw new InvalidOperationException("Paystack did not confirm the requested operation.");
        }

        return result;
    }

    private sealed record PaystackEnvelope<TData>(
        [property: JsonPropertyName("status")] bool Status,
        [property: JsonPropertyName("message")] string? Message,
        [property: JsonPropertyName("data")] TData? Data);

    private sealed record PaystackInitializationResponse(
        [property: JsonPropertyName("authorization_url")] string? AuthorizationUrl);

    private sealed record PaystackTransactionResponse(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("reference")] string? Reference,
        [property: JsonPropertyName("amount")] long Amount,
        [property: JsonPropertyName("currency")] string? Currency,
        [property: JsonPropertyName("paid_at")] DateTimeOffset? PaidAt,
        [property: JsonPropertyName("customer")] PaystackCustomer? Customer);

    private sealed record PaystackCustomer([property: JsonPropertyName("email")] string? Email);

}
