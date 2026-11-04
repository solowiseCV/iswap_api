using System.ComponentModel.DataAnnotations;
using ISwaps.Application.Abstractions.Admin;
using ISwaps.Domain.Enums;

namespace ISwaps.API.Contracts;

/// <summary>Changes whether an account is permitted to use the marketplace.</summary>
public sealed record SetAdminUserStatusRequest
{
    public required bool IsDisabled { get; init; }

    [Required, MinLength(1), MaxLength(500)]
    public required string Reason { get; init; }
}

/// <summary>Suspends or removes a listing as a moderation action.</summary>
public sealed record ModerateAdminListingRequest
{
    public required AdminListingAction Action { get; init; }

    [Required, MinLength(1), MaxLength(500)]
    public required string Reason { get; init; }
}

/// <summary>Moves a report into review, resolves it, or dismisses it.</summary>
public sealed record UpdateAdminReportRequest
{
    public required ReportStatus Status { get; init; }

    [Required, MinLength(1), MaxLength(500)]
    public required string Reason { get; init; }
}

/// <summary>Updates subscription plan pricing, duration, name, or availability.</summary>
public sealed record UpdateAdminSubscriptionPlanRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public required string Name { get; init; }

    [Range(1, long.MaxValue)]
    public required long AmountKobo { get; init; }

    [Range(1, 3650)]
    public required int DurationDays { get; init; }

    public required bool IsActive { get; init; }

    [Required, MinLength(1), MaxLength(500)]
    public required string Reason { get; init; }
}

/// <summary>A page of administrator results with pagination metadata.</summary>
public sealed record AdminPagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>An account record displayed to administrators.</summary>
public sealed record AdminUserResponse(
    Guid Id,
    string Email,
    string? DisplayName,
    bool EmailConfirmed,
    bool IsDisabled,
    DateTimeOffset? CreatedAt);

/// <summary>A listing record displayed for moderation.</summary>
public sealed record AdminListingResponse(
    Guid Id,
    Guid OwnerId,
    string OwnerEmail,
    string? OwnerDisplayName,
    Guid DeviceModelId,
    string BrandName,
    string ModelName,
    ListingStatus Status,
    ListingIntent Intent,
    string State,
    string City,
    string Description,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt);

/// <summary>A report and the target details available for moderator review.</summary>
public sealed record AdminReportResponse(
    Guid Id,
    Guid ReporterUserId,
    string ReporterEmail,
    Guid? ReportedUserId,
    string? ReportedUserEmail,
    Guid? ListingId,
    Guid? MessageId,
    string? ReportedMessage,
    Guid? ConversationId,
    string Reason,
    string? Explanation,
    ReportStatus Status,
    Guid? ResolvedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt);

/// <summary>A subscription record displayed to administrators.</summary>
public sealed record AdminSubscriptionResponse(
    Guid Id,
    Guid UserId,
    string UserEmail,
    Guid PlanId,
    string PlanName,
    SubscriptionStatus Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool AutoRenewEnabled,
    DateTimeOffset CreatedAt);

/// <summary>A read-only payment record displayed for transaction inspection.</summary>
public sealed record AdminPaymentResponse(
    Guid Id,
    Guid UserId,
    string UserEmail,
    Guid? SubscriptionId,
    long AmountKobo,
    string Currency,
    string Provider,
    string ProviderReference,
    string? ProviderTransactionId,
    PaymentStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? VerifiedAt);

/// <summary>A subscription plan configuration.</summary>
public sealed record AdminSubscriptionPlanResponse(
    Guid Id,
    string Name,
    long AmountKobo,
    int DurationDays,
    bool IsActive);

/// <summary>Aggregate operational counts for the administrator dashboard.</summary>
public sealed record AdminDashboardResponse(
    int TotalUsers,
    int DisabledUsers,
    int ActiveListings,
    int SuspendedListings,
    int OpenReports,
    int ActiveSubscriptions,
    int SuccessfulPayments,
    long SuccessfulPaymentAmountKobo);

/// <summary>A recorded administrative action.</summary>
public sealed record AdminAuditLogResponse(
    Guid Id,
    Guid ActorUserId,
    string ActorEmail,
    string Action,
    string TargetType,
    Guid TargetId,
    string Reason,
    DateTimeOffset CreatedAt);
