using System.ComponentModel.DataAnnotations;

namespace ISwaps.API.Contracts;

/// <summary>Describes a subscription plan available for purchase.</summary>
public sealed record SubscriptionPlanResponse(
    Guid Id,
    string Name,
    long AmountKobo,
    string Currency,
    int DurationDays);

/// <summary>Describes the signed-in user's current subscription.</summary>
public sealed record CurrentSubscriptionResponse(
    Guid Id,
    string PlanName,
    long AmountKobo,
    string Currency,
    string Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool AutoRenewEnabled,
    DateTimeOffset? LastPaymentFailedAt);

/// <summary>Initializes a Paystack payment for a subscription plan.</summary>
public sealed record InitializeSubscriptionRequest
{
    [Required]
    public Guid PlanId { get; init; }

    public bool ConsentToAutoRenew { get; init; }
}

/// <summary>Contains the Paystack checkout URL and the server-generated payment reference.</summary>
public sealed record InitializeSubscriptionResponse(string AuthorizationUrl, string Reference);

/// <summary>Requests server-side verification of a Paystack transaction.</summary>
public sealed record VerifySubscriptionPaymentRequest
{
    [Required, MaxLength(200)]
    public required string Reference { get; init; }
}

/// <summary>Describes the verified payment and activated subscription period.</summary>
public sealed record VerifySubscriptionPaymentResponse(
    string Reference,
    string Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt);
