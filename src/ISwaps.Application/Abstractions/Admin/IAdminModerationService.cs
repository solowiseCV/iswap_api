using ISwaps.Domain.Enums;

namespace ISwaps.Application.Abstractions.Admin;

public interface IAdminModerationService
{
    Task<AdminPage<AdminUserItem>> GetUsersAsync(
        string? search,
        bool? isDisabled,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<AdminResult<AdminUserItem>> SetUserStatusAsync(
        Guid userId,
        bool isDisabled,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken);

    Task<AdminPage<AdminListingItem>> GetListingsAsync(
        string? search,
        ListingStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<AdminResult<AdminListingItem>> ModerateListingAsync(
        Guid listingId,
        AdminListingAction action,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken);

    Task<AdminPage<AdminReportItem>> GetReportsAsync(
        ReportStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<AdminResult<AdminReportItem>> UpdateReportStatusAsync(
        Guid reportId,
        ReportStatus status,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken);

    Task<AdminPage<AdminSubscriptionItem>> GetSubscriptionsAsync(
        SubscriptionStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<AdminPage<AdminPaymentItem>> GetPaymentsAsync(
        PaymentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AdminSubscriptionPlanItem>> GetSubscriptionPlansAsync(
        CancellationToken cancellationToken);

    Task<AdminResult<AdminSubscriptionPlanItem>> UpdateSubscriptionPlanAsync(
        Guid planId,
        string name,
        long amountKobo,
        int durationDays,
        bool isActive,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken);

    Task<AdminDashboardItem> GetDashboardAsync(CancellationToken cancellationToken);

    Task<AdminPage<AdminAuditLogItem>> GetAuditLogsAsync(
        string? targetType,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}
