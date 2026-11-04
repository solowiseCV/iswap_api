namespace ISwaps.Application.Abstractions.Subscriptions;

public sealed record SubscriptionPlanItem(
    Guid Id,
    string Name,
    long AmountKobo,
    string Currency,
    int DurationDays);

public sealed record CurrentSubscriptionItem(
    Guid Id,
    string PlanName,
    long AmountKobo,
    string Currency,
    string Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool AutoRenewEnabled,
    DateTimeOffset? LastPaymentFailedAt);

public sealed record SubscriptionPaymentInitialization(
    string AuthorizationUrl,
    string Reference);

public sealed record SubscriptionPaymentVerification(
    string Reference,
    string Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt);

public sealed record SubscriptionResult<T>(
    SubscriptionOperationStatus Status,
    T? Value = default,
    string? ErrorCode = null,
    string? ErrorDescription = null)
{
    public static SubscriptionResult<T> Success(T value) =>
        new(SubscriptionOperationStatus.Succeeded, value);

    public static SubscriptionResult<T> Failure(
        SubscriptionOperationStatus status,
        string? errorCode = null,
        string? errorDescription = null) =>
        new(status, ErrorCode: errorCode, ErrorDescription: errorDescription);
}

public enum SubscriptionOperationStatus
{
    Succeeded,
    InvalidInput,
    NotFound,
    Conflict,
    Unavailable,
    InvalidSignature
}

public interface ISubscriptionService
{
    Task<IReadOnlyList<SubscriptionPlanItem>> GetPlansAsync(CancellationToken cancellationToken);

    Task<CurrentSubscriptionItem?> GetCurrentAsync(Guid userId, CancellationToken cancellationToken);

    Task<SubscriptionResult<SubscriptionPaymentInitialization>> InitializePaymentAsync(
        Guid userId,
        Guid planId,
        bool consentToAutoRenew,
        CancellationToken cancellationToken);

    Task<SubscriptionResult<SubscriptionPaymentVerification>> VerifyPaymentAsync(
        Guid userId,
        string reference,
        CancellationToken cancellationToken);

    Task<SubscriptionResult<bool>> ProcessWebhookAsync(
        byte[] rawBody,
        string? signature,
        CancellationToken cancellationToken);

    Task<SubscriptionResult<bool>> CancelRenewalAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<int> ExpireSubscriptionsAsync(CancellationToken cancellationToken);
}

public sealed record PaystackInitializationResult(string AuthorizationUrl);

public sealed record PaystackTransactionResult(
    string Reference,
    string Status,
    long AmountKobo,
    string Currency,
    string TransactionId,
    string CustomerEmail,
    DateTimeOffset? PaidAt);

public interface IPaystackGateway
{
    bool IsConfigured { get; }

    string? RecurringPlanCode { get; }

    Task<PaystackInitializationResult> InitializeAsync(
        string email,
        long amountKobo,
        string reference,
        string? callbackUrl,
        bool enableAutoRenew,
        CancellationToken cancellationToken);

    Task<PaystackTransactionResult> VerifyAsync(
        string reference,
        CancellationToken cancellationToken);

    bool IsValidWebhookSignature(byte[] rawBody, string? signature);

    Task DisableSubscriptionAsync(
        string subscriptionCode,
        string emailToken,
        CancellationToken cancellationToken);
}
