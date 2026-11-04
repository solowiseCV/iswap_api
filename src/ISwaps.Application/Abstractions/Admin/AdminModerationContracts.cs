using ISwaps.Domain.Enums;

namespace ISwaps.Application.Abstractions.Admin;

public enum AdminOperationStatus
{
    Succeeded,
    InvalidInput,
    NotFound,
    Conflict
}

public enum AdminListingAction
{
    Suspend,
    Remove
}

public sealed record AdminError(string Code, string Description);

public sealed record AdminResult<T>(
    AdminOperationStatus Status,
    T? Value = default,
    IReadOnlyList<AdminError>? Errors = null)
{
    public static AdminResult<T> Success(T value) => new(AdminOperationStatus.Succeeded, value);

    public static AdminResult<T> Failure(
        AdminOperationStatus status,
        string code,
        string description) =>
        new(status, Errors: [new AdminError(code, description)]);
}

public sealed record AdminPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AdminUserItem(
    Guid Id,
    string Email,
    string? DisplayName,
    bool EmailConfirmed,
    bool IsDisabled,
    DateTimeOffset? CreatedAt);

public sealed record AdminListingItem(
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

public sealed record AdminReportItem(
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

public sealed record AdminSubscriptionItem(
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

public sealed record AdminPaymentItem(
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

public sealed record AdminSubscriptionPlanItem(
    Guid Id,
    string Name,
    long AmountKobo,
    int DurationDays,
    bool IsActive);

public sealed record AdminDashboardItem(
    int TotalUsers,
    int DisabledUsers,
    int ActiveListings,
    int SuspendedListings,
    int OpenReports,
    int ActiveSubscriptions,
    int SuccessfulPayments,
    long SuccessfulPaymentAmountKobo);

public sealed record AdminAuditLogItem(
    Guid Id,
    Guid ActorUserId,
    string ActorEmail,
    string Action,
    string TargetType,
    Guid TargetId,
    string Reason,
    DateTimeOffset CreatedAt);
