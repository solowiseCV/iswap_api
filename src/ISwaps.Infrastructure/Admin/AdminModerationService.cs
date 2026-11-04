using ISwaps.Application.Abstractions.Admin;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ISwaps.Infrastructure.Admin;

public sealed class AdminModerationService(AppDbContext dbContext) : IAdminModerationService
{
    private readonly AppDbContext _dbContext = dbContext;

    public async Task<AdminPage<AdminUserItem>> GetUsersAsync(
        string? search,
        bool? isDisabled,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ValidatePage(page, pageSize);
        var query =
            from user in _dbContext.Users.AsNoTracking()
            join profileCandidate in _dbContext.UserProfiles.AsNoTracking()
                on user.Id equals profileCandidate.Id into profiles
            from profile in profiles.DefaultIfEmpty()
            select new { User = user, Profile = profile };

        if (isDisabled.HasValue)
        {
            query = query.Where(item => item.User.IsDisabled == isDisabled.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item =>
                (item.User.Email != null && item.User.Email.ToLower().Contains(term))
                || (item.Profile != null && item.Profile.DisplayName.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.Profile == null ? null : (DateTimeOffset?)item.Profile.CreatedAt)
            .ThenBy(item => item.User.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminUserItem(
                item.User.Id,
                item.User.Email ?? string.Empty,
                item.Profile == null ? null : item.Profile.DisplayName,
                item.User.EmailConfirmed,
                item.User.IsDisabled,
                item.Profile == null ? null : (DateTimeOffset?)item.Profile.CreatedAt))
            .ToArrayAsync(cancellationToken);
        return new AdminPage<AdminUserItem>(items, page, pageSize, totalCount);
    }

    public async Task<AdminResult<AdminUserItem>> SetUserStatusAsync(
        Guid userId,
        bool isDisabled,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (!IsValidReason(reason) || administratorId == Guid.Empty)
        {
            return Invalid<AdminUserItem>("A valid administrator and reason are required.");
        }

        if (userId == administratorId && isDisabled)
        {
            return AdminResult<AdminUserItem>.Failure(
                AdminOperationStatus.Conflict,
                "CannotDisableSelf",
                "An administrator cannot disable their own account.");
        }

        var user = await _dbContext.Users
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return AdminResult<AdminUserItem>.Failure(AdminOperationStatus.NotFound, "UserNotFound", "The user was not found.");
        }

        if (user.IsDisabled != isDisabled)
        {
            user.IsDisabled = isDisabled;
            if (isDisabled)
            {
                var refreshTokens = await _dbContext.RefreshTokens
                    .Where(token => token.UserId == userId && token.RevokedAt == null)
                    .ToArrayAsync(cancellationToken);
                var revokedAt = DateTimeOffset.UtcNow;
                foreach (var refreshToken in refreshTokens)
                {
                    refreshToken.Revoke(revokedAt);
                }
            }

            _dbContext.AdminAuditLogs.Add(new AdminAuditLog(
                administratorId,
                isDisabled ? "UserDisabled" : "UserEnabled",
                "User",
                user.Id,
                reason));
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var item = await GetUserAsync(userId, cancellationToken);
        return AdminResult<AdminUserItem>.Success(item!);
    }

    public async Task<AdminPage<AdminListingItem>> GetListingsAsync(
        string? search,
        ListingStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ValidatePage(page, pageSize);
        var query =
            from listing in _dbContext.Listings.AsNoTracking()
            join model in _dbContext.DeviceModels.AsNoTracking() on listing.DeviceModelId equals model.Id
            join brand in _dbContext.DeviceBrands.AsNoTracking() on model.BrandId equals brand.Id
            join user in _dbContext.Users.AsNoTracking() on listing.OwnerId equals user.Id
            join profile in _dbContext.UserProfiles.AsNoTracking() on user.Id equals profile.Id into profiles
            from profile in profiles.DefaultIfEmpty()
            select new { Listing = listing, Model = model, Brand = brand, User = user, Profile = profile };

        if (status.HasValue)
        {
            query = query.Where(item => item.Listing.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item =>
                item.Listing.Description.ToLower().Contains(term)
                || (item.User.Email != null && item.User.Email.ToLower().Contains(term))
                || item.Brand.Name.ToLower().Contains(term)
                || item.Model.Name.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.Listing.CreatedAt)
            .ThenBy(item => item.Listing.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminListingItem(
                item.Listing.Id,
                item.Listing.OwnerId,
                item.User.Email ?? string.Empty,
                item.Profile == null ? null : item.Profile.DisplayName,
                item.Listing.DeviceModelId,
                item.Brand.Name,
                item.Model.Name,
                item.Listing.Status,
                item.Listing.Intent,
                item.Listing.State,
                item.Listing.City,
                item.Listing.Description,
                item.Listing.CreatedAt,
                item.Listing.PublishedAt,
                item.Listing.ExpiresAt))
            .ToArrayAsync(cancellationToken);
        return new AdminPage<AdminListingItem>(items, page, pageSize, totalCount);
    }

    public async Task<AdminResult<AdminListingItem>> ModerateListingAsync(
        Guid listingId,
        AdminListingAction action,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(action) || !IsValidReason(reason) || administratorId == Guid.Empty)
        {
            return Invalid<AdminListingItem>("A supported action, administrator, and reason are required.");
        }

        var listing = await _dbContext.Listings
            .SingleOrDefaultAsync(candidate => candidate.Id == listingId, cancellationToken);
        if (listing is null)
        {
            return AdminResult<AdminListingItem>.Failure(
                AdminOperationStatus.NotFound,
                "ListingNotFound",
                "The listing was not found.");
        }

        if (action == AdminListingAction.Suspend && listing.Status != ListingStatus.Suspended)
        {
            try
            {
                listing.Suspend();
            }
            catch (InvalidOperationException exception)
            {
                return Conflict<AdminListingItem>("InvalidListingTransition", exception.Message);
            }

            _dbContext.Notifications.Add(new Notification(
                listing.OwnerId,
                NotificationType.ListingSuspended,
                "Listing suspended",
                "Your listing is no longer visible in discovery.",
                $"/api/v1/listings/{listing.Id}",
                $"listing-suspended:{listing.Id}"));
        }
        else if (action == AdminListingAction.Remove && listing.Status != ListingStatus.Removed)
        {
            try
            {
                listing.ChangeStatus(ListingStatus.Removed);
            }
            catch (InvalidOperationException exception)
            {
                return Conflict<AdminListingItem>("InvalidListingTransition", exception.Message);
            }

            _dbContext.Notifications.Add(new Notification(
                listing.OwnerId,
                NotificationType.ListingRemoved,
                "Listing removed",
                "Your listing has been removed from discovery.",
                $"/api/v1/listings/{listing.Id}",
                $"listing-removed:{listing.Id}"));
        }
        else
        {
            return AdminResult<AdminListingItem>.Success(
                (await GetListingAsync(listingId, cancellationToken))!);
        }

        _dbContext.AdminAuditLogs.Add(new AdminAuditLog(
            administratorId,
            action == AdminListingAction.Suspend ? "ListingSuspended" : "ListingRemoved",
            "Listing",
            listing.Id,
            reason));
        await _dbContext.SaveChangesAsync(cancellationToken);
        var result = await GetListingAsync(listingId, cancellationToken);
        return result is null
            ? AdminResult<AdminListingItem>.Failure(AdminOperationStatus.NotFound, "ListingNotFound", "The listing was not found.")
            : AdminResult<AdminListingItem>.Success(result);
    }

    public async Task<AdminPage<AdminReportItem>> GetReportsAsync(
        ReportStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ValidatePage(page, pageSize);
        var query =
            from report in _dbContext.Reports.AsNoTracking()
            join reporter in _dbContext.Users.AsNoTracking() on report.ReporterUserId equals reporter.Id
            join reportedUserCandidate in _dbContext.Users.AsNoTracking()
                on report.ReportedUserId equals reportedUserCandidate.Id into reportedUsers
            from reportedUser in reportedUsers.DefaultIfEmpty()
            select new { Report = report, Reporter = reporter, ReportedUser = reportedUser };

        if (status.HasValue)
        {
            query = query.Where(item => item.Report.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.Report.CreatedAt)
            .ThenBy(item => item.Report.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminReportItem(
                item.Report.Id,
                item.Report.ReporterUserId,
                item.Reporter.Email ?? string.Empty,
                item.Report.ReportedUserId,
                item.ReportedUser == null ? null : item.ReportedUser.Email,
                item.Report.ListingId,
                item.Report.MessageId,
                _dbContext.Messages
                    .Where(message => message.Id == item.Report.MessageId)
                    .Select(message => message.Body)
                    .FirstOrDefault(),
                item.Report.ConversationId,
                item.Report.Reason,
                item.Report.Explanation,
                item.Report.Status,
                item.Report.ResolvedByUserId,
                item.Report.CreatedAt,
                item.Report.ResolvedAt))
            .ToArrayAsync(cancellationToken);
        return new AdminPage<AdminReportItem>(items, page, pageSize, totalCount);
    }

    public async Task<AdminResult<AdminReportItem>> UpdateReportStatusAsync(
        Guid reportId,
        ReportStatus status,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(status) || status == ReportStatus.Open
            || !IsValidReason(reason) || administratorId == Guid.Empty)
        {
            return Invalid<AdminReportItem>("A valid report status, administrator, and reason are required.");
        }

        var report = await _dbContext.Reports
            .SingleOrDefaultAsync(candidate => candidate.Id == reportId, cancellationToken);
        if (report is null)
        {
            return AdminResult<AdminReportItem>.Failure(
                AdminOperationStatus.NotFound,
                "ReportNotFound",
                "The report was not found.");
        }

        if (report.Status != status)
        {
            try
            {
                if (status == ReportStatus.UnderReview)
                {
                    report.StartReview();
                }
                else
                {
                    report.Resolve(administratorId, status);
                }
            }
            catch (InvalidOperationException exception)
            {
                return Conflict<AdminReportItem>("InvalidReportTransition", exception.Message);
            }

            _dbContext.AdminAuditLogs.Add(new AdminAuditLog(
                administratorId,
                $"Report{status}",
                "Report",
                report.Id,
                reason));
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var updatedPage = await GetReportsAsync(null, 1, 1, cancellationToken);
        var updated = updatedPage.Items.FirstOrDefault(item => item.Id == reportId);
        return updated is null
            ? AdminResult<AdminReportItem>.Failure(AdminOperationStatus.NotFound, "ReportNotFound", "The report was not found.")
            : AdminResult<AdminReportItem>.Success(updated);
    }

    public async Task<AdminPage<AdminSubscriptionItem>> GetSubscriptionsAsync(
        SubscriptionStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ValidatePage(page, pageSize);
        var query =
            from subscription in _dbContext.Subscriptions.AsNoTracking()
            join user in _dbContext.Users.AsNoTracking() on subscription.UserId equals user.Id
            join plan in _dbContext.SubscriptionPlans.AsNoTracking()
                on subscription.SubscriptionPlanId equals plan.Id
            select new { Subscription = subscription, User = user, Plan = plan };

        if (status.HasValue)
        {
            query = query.Where(item => item.Subscription.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.Subscription.CreatedAt)
            .ThenBy(item => item.Subscription.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminSubscriptionItem(
                item.Subscription.Id,
                item.Subscription.UserId,
                item.User.Email ?? string.Empty,
                item.Plan.Id,
                item.Plan.Name,
                item.Subscription.Status,
                item.Subscription.StartsAt,
                item.Subscription.EndsAt,
                item.Subscription.AutoRenewEnabled,
                item.Subscription.CreatedAt))
            .ToArrayAsync(cancellationToken);
        return new AdminPage<AdminSubscriptionItem>(items, page, pageSize, totalCount);
    }

    public async Task<AdminPage<AdminPaymentItem>> GetPaymentsAsync(
        PaymentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ValidatePage(page, pageSize);
        var query =
            from payment in _dbContext.PaymentTransactions.AsNoTracking()
            join user in _dbContext.Users.AsNoTracking() on payment.UserId equals user.Id
            select new { Payment = payment, User = user };

        if (status.HasValue)
        {
            query = query.Where(item => item.Payment.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.Payment.CreatedAt)
            .ThenBy(item => item.Payment.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminPaymentItem(
                item.Payment.Id,
                item.Payment.UserId,
                item.User.Email ?? string.Empty,
                item.Payment.SubscriptionId,
                item.Payment.AmountKobo,
                item.Payment.Currency,
                item.Payment.Provider,
                item.Payment.ProviderReference,
                item.Payment.ProviderTransactionId,
                item.Payment.Status,
                item.Payment.CreatedAt,
                item.Payment.VerifiedAt))
            .ToArrayAsync(cancellationToken);
        return new AdminPage<AdminPaymentItem>(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<AdminSubscriptionPlanItem>> GetSubscriptionPlansAsync(
        CancellationToken cancellationToken) =>
        await _dbContext.SubscriptionPlans
            .AsNoTracking()
            .OrderBy(plan => plan.Name)
            .Select(plan => new AdminSubscriptionPlanItem(
                plan.Id, plan.Name, plan.AmountKobo, plan.DurationDays, plan.IsActive))
            .ToArrayAsync(cancellationToken);

    public async Task<AdminResult<AdminSubscriptionPlanItem>> UpdateSubscriptionPlanAsync(
        Guid planId,
        string name,
        long amountKobo,
        int durationDays,
        bool isActive,
        Guid administratorId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100
            || amountKobo <= 0 || durationDays <= 0
            || !IsValidReason(reason) || administratorId == Guid.Empty)
        {
            return Invalid<AdminSubscriptionPlanItem>("A valid plan, administrator, and reason are required.");
        }

        var plan = await _dbContext.SubscriptionPlans
            .SingleOrDefaultAsync(candidate => candidate.Id == planId, cancellationToken);
        if (plan is null)
        {
            return AdminResult<AdminSubscriptionPlanItem>.Failure(
                AdminOperationStatus.NotFound,
                "PlanNotFound",
                "The subscription plan was not found.");
        }

        var normalizedName = name.Trim();
        if (await _dbContext.SubscriptionPlans.AnyAsync(
                candidate => candidate.Id != planId
                    && candidate.Name.ToLower() == normalizedName.ToLower(),
                cancellationToken))
        {
            return Conflict<AdminSubscriptionPlanItem>("PlanNameInUse", "A subscription plan already uses that name.");
        }

        plan.Update(normalizedName, amountKobo, durationDays, isActive);
        _dbContext.AdminAuditLogs.Add(new AdminAuditLog(
            administratorId,
            "SubscriptionPlanUpdated",
            "SubscriptionPlan",
            plan.Id,
            reason));
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Conflict<AdminSubscriptionPlanItem>("PlanNameInUse", "A subscription plan already uses that name.");
        }

        return AdminResult<AdminSubscriptionPlanItem>.Success(new AdminSubscriptionPlanItem(
            plan.Id, plan.Name, plan.AmountKobo, plan.DurationDays, plan.IsActive));
    }

    public async Task<AdminDashboardItem> GetDashboardAsync(CancellationToken cancellationToken)
    {
        var successfulPayments = _dbContext.PaymentTransactions
            .Where(payment => payment.Status == PaymentStatus.Successful);
        return new AdminDashboardItem(
            await _dbContext.Users.CountAsync(cancellationToken),
            await _dbContext.Users.CountAsync(user => user.IsDisabled, cancellationToken),
            await _dbContext.Listings.CountAsync(listing => listing.Status == ListingStatus.Active, cancellationToken),
            await _dbContext.Listings.CountAsync(listing => listing.Status == ListingStatus.Suspended, cancellationToken),
            await _dbContext.Reports.CountAsync(
                report => report.Status == ReportStatus.Open || report.Status == ReportStatus.UnderReview,
                cancellationToken),
            await _dbContext.Subscriptions.CountAsync(
                subscription => subscription.Status == SubscriptionStatus.Active
                    || subscription.Status == SubscriptionStatus.PastDue,
                cancellationToken),
            await successfulPayments.CountAsync(cancellationToken),
            await successfulPayments.SumAsync(payment => (long?)payment.AmountKobo, cancellationToken) ?? 0);
    }

    public async Task<AdminPage<AdminAuditLogItem>> GetAuditLogsAsync(
        string? targetType,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ValidatePage(page, pageSize);
        var query =
            from entry in _dbContext.AdminAuditLogs.AsNoTracking()
            join actor in _dbContext.Users.AsNoTracking() on entry.ActorUserId equals actor.Id
            select new { Entry = entry, Actor = actor };
        if (!string.IsNullOrWhiteSpace(targetType))
        {
            var term = targetType.Trim().ToLowerInvariant();
            query = query.Where(item => item.Entry.TargetType.ToLower() == term);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.Entry.CreatedAt)
            .ThenBy(item => item.Entry.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(item => new AdminAuditLogItem(
                item.Entry.Id,
                item.Entry.ActorUserId,
                item.Actor.Email ?? string.Empty,
                item.Entry.Action,
                item.Entry.TargetType,
                item.Entry.TargetId,
                item.Entry.Reason,
                item.Entry.CreatedAt))
            .ToArrayAsync(cancellationToken);
        return new AdminPage<AdminAuditLogItem>(items, page, pageSize, totalCount);
    }

    private async Task<AdminUserItem?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from user in _dbContext.Users.AsNoTracking()
               join profileCandidate in _dbContext.UserProfiles.AsNoTracking()
                   on user.Id equals profileCandidate.Id into profiles
               from profile in profiles.DefaultIfEmpty()
               where user.Id == userId
               select new AdminUserItem(
                   user.Id,
                   user.Email ?? string.Empty,
                   profile == null ? null : profile.DisplayName,
                   user.EmailConfirmed,
                   user.IsDisabled,
                   profile == null ? null : (DateTimeOffset?)profile.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<AdminListingItem?> GetListingAsync(
        Guid listingId,
        CancellationToken cancellationToken) =>
        await (from listing in _dbContext.Listings.AsNoTracking()
               join model in _dbContext.DeviceModels.AsNoTracking() on listing.DeviceModelId equals model.Id
               join brand in _dbContext.DeviceBrands.AsNoTracking() on model.BrandId equals brand.Id
               join user in _dbContext.Users.AsNoTracking() on listing.OwnerId equals user.Id
               join profile in _dbContext.UserProfiles.AsNoTracking() on user.Id equals profile.Id into profiles
               from profile in profiles.DefaultIfEmpty()
               where listing.Id == listingId
               select new AdminListingItem(
                   listing.Id,
                   listing.OwnerId,
                   user.Email ?? string.Empty,
                   profile == null ? null : profile.DisplayName,
                   listing.DeviceModelId,
                   brand.Name,
                   model.Name,
                   listing.Status,
                   listing.Intent,
                   listing.State,
                   listing.City,
                   listing.Description,
                   listing.CreatedAt,
                   listing.PublishedAt,
                   listing.ExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);

    private static bool IsValidReason(string reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= 500;

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(page), "Page must be positive and page size must be between 1 and 100.");
        }
    }

    private static AdminResult<T> Invalid<T>(string message) =>
        AdminResult<T>.Failure(AdminOperationStatus.InvalidInput, "InvalidAdminAction", message);

    private static AdminResult<T> Conflict<T>(string code, string message) =>
        AdminResult<T>.Failure(AdminOperationStatus.Conflict, code, message);
}
