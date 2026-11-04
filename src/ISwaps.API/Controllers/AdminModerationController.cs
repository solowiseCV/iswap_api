using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Admin;
using ISwaps.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/v1/admin")]
public sealed class AdminModerationController(IAdminModerationService adminService) : ControllerBase
{
    /// <summary>Searches and filters user accounts.</summary>
    [HttpGet("users")]
    [ProducesResponseType<AdminPagedResponse<AdminUserResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminPagedResponse<AdminUserResponse>>> GetUsers(
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery] bool? isDisabled,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await adminService.GetUsersAsync(search, isDisabled, page, pageSize, cancellationToken);
        return Ok(ToResponse(result, ToResponse));
    }

    /// <summary>Disables or re-enables a user account and records the administrative action.</summary>
    [HttpPatch("users/{id:guid}/status")]
    [ProducesResponseType<AdminUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminUserResponse>> SetUserStatus(
        Guid id,
        SetAdminUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdministratorId(out var administratorId))
        {
            return Unauthorized();
        }

        var result = await adminService.SetUserStatusAsync(
            id, request.IsDisabled, administratorId, request.Reason, cancellationToken);
        return ToActionResult(result, ToResponse);
    }

    /// <summary>Searches and filters listings, including inactive and removed records.</summary>
    [HttpGet("listings")]
    [ProducesResponseType<AdminPagedResponse<AdminListingResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminPagedResponse<AdminListingResponse>>> GetListings(
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery] ListingStatus? status,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["status"] = ["A supported listing status is required."] }));
        }

        var result = await adminService.GetListingsAsync(search, status, page, pageSize, cancellationToken);
        return Ok(ToResponse(result, ToResponse));
    }

    /// <summary>Suspends or removes a listing and records the administrative action.</summary>
    [HttpPatch("listings/{id:guid}/status")]
    [ProducesResponseType<AdminListingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminListingResponse>> ModerateListing(
        Guid id,
        ModerateAdminListingRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdministratorId(out var administratorId))
        {
            return Unauthorized();
        }

        var result = await adminService.ModerateListingAsync(
            id, request.Action, administratorId, request.Reason, cancellationToken);
        return ToActionResult(result, ToResponse);
    }

    /// <summary>Lists user reports for moderation.</summary>
    [HttpGet("reports")]
    [ProducesResponseType<AdminPagedResponse<AdminReportResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminPagedResponse<AdminReportResponse>>> GetReports(
        [FromQuery] ReportStatus? status,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["status"] = ["A supported report status is required."] }));
        }

        var result = await adminService.GetReportsAsync(status, page, pageSize, cancellationToken);
        return Ok(ToResponse(result, ToResponse));
    }

    /// <summary>Moves a report into review, resolves it, or dismisses it.</summary>
    [HttpPatch("reports/{id:guid}")]
    [ProducesResponseType<AdminReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminReportResponse>> UpdateReport(
        Guid id,
        UpdateAdminReportRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdministratorId(out var administratorId))
        {
            return Unauthorized();
        }

        var result = await adminService.UpdateReportStatusAsync(
            id, request.Status, administratorId, request.Reason, cancellationToken);
        return ToActionResult(result, ToResponse);
    }

    /// <summary>Lists subscriptions with optional status filtering.</summary>
    [HttpGet("subscriptions")]
    [ProducesResponseType<AdminPagedResponse<AdminSubscriptionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminPagedResponse<AdminSubscriptionResponse>>> GetSubscriptions(
        [FromQuery] SubscriptionStatus? status,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["status"] = ["A supported subscription status is required."] }));
        }

        var result = await adminService.GetSubscriptionsAsync(status, page, pageSize, cancellationToken);
        return Ok(ToResponse(result, ToResponse));
    }

    /// <summary>Inspects payment records. Payment records cannot be modified through the admin API.</summary>
    [HttpGet("payments")]
    [ProducesResponseType<AdminPagedResponse<AdminPaymentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminPagedResponse<AdminPaymentResponse>>> GetPayments(
        [FromQuery] PaymentStatus? status,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["status"] = ["A supported payment status is required."] }));
        }

        var result = await adminService.GetPaymentsAsync(status, page, pageSize, cancellationToken);
        return Ok(ToResponse(result, ToResponse));
    }

    /// <summary>Lists all subscription plans, including inactive plans.</summary>
    [HttpGet("subscription-plans")]
    [ProducesResponseType<IReadOnlyList<AdminSubscriptionPlanResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminSubscriptionPlanResponse>>> GetSubscriptionPlans(
        CancellationToken cancellationToken) =>
        Ok((await adminService.GetSubscriptionPlansAsync(cancellationToken)).Select(ToResponse).ToArray());

    /// <summary>Updates subscription plan pricing, duration, name, or availability.</summary>
    [HttpPut("subscription-plans/{id:guid}")]
    [ProducesResponseType<AdminSubscriptionPlanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminSubscriptionPlanResponse>> UpdateSubscriptionPlan(
        Guid id,
        UpdateAdminSubscriptionPlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdministratorId(out var administratorId))
        {
            return Unauthorized();
        }

        var result = await adminService.UpdateSubscriptionPlanAsync(
            id,
            request.Name,
            request.AmountKobo,
            request.DurationDays,
            request.IsActive,
            administratorId,
            request.Reason,
            cancellationToken);
        return ToActionResult(result, ToResponse);
    }

    /// <summary>Returns aggregate marketplace and payment statistics.</summary>
    [HttpGet("dashboard")]
    [ProducesResponseType<AdminDashboardResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDashboardResponse>> GetDashboard(CancellationToken cancellationToken) =>
        Ok(ToResponse(await adminService.GetDashboardAsync(cancellationToken)));

    /// <summary>Lists the audit trail for administrative changes.</summary>
    [HttpGet("audit-logs")]
    [ProducesResponseType<AdminPagedResponse<AdminAuditLogResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminPagedResponse<AdminAuditLogResponse>>> GetAuditLogs(
        [FromQuery, MaxLength(80)] string? targetType,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await adminService.GetAuditLogsAsync(targetType, page, pageSize, cancellationToken);
        return Ok(ToResponse(result, ToResponse));
    }

    private bool TryGetAdministratorId(out Guid administratorId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out administratorId);

    private ActionResult<TResponse> ToActionResult<TItem, TResponse>(
        AdminResult<TItem> result,
        Func<TItem, TResponse> map) =>
        result.Status switch
        {
            AdminOperationStatus.Succeeded when result.Value is not null => Ok(map(result.Value)),
            AdminOperationStatus.NotFound => NotFound(),
            AdminOperationStatus.Conflict => Conflict(ToProblem(result.Errors)),
            _ => BadRequest(ToValidationProblem(result.Errors))
        };

    private static AdminPagedResponse<TResponse> ToResponse<TItem, TResponse>(
        AdminPage<TItem> page,
        Func<TItem, TResponse> map) =>
        new(page.Items.Select(map).ToArray(), page.Page, page.PageSize, page.TotalCount);

    private static AdminUserResponse ToResponse(AdminUserItem item) =>
        new(item.Id, item.Email, item.DisplayName, item.EmailConfirmed, item.IsDisabled, item.CreatedAt);

    private static AdminListingResponse ToResponse(AdminListingItem item) =>
        new(item.Id, item.OwnerId, item.OwnerEmail, item.OwnerDisplayName, item.DeviceModelId,
            item.BrandName, item.ModelName, item.Status, item.Intent, item.State, item.City,
            item.Description, item.CreatedAt, item.PublishedAt, item.ExpiresAt);

    private static AdminReportResponse ToResponse(AdminReportItem item) =>
        new(item.Id, item.ReporterUserId, item.ReporterEmail, item.ReportedUserId, item.ReportedUserEmail,
            item.ListingId, item.MessageId, item.ReportedMessage, item.ConversationId, item.Reason,
            item.Explanation, item.Status, item.ResolvedByUserId, item.CreatedAt, item.ResolvedAt);

    private static AdminSubscriptionResponse ToResponse(AdminSubscriptionItem item) =>
        new(item.Id, item.UserId, item.UserEmail, item.PlanId, item.PlanName, item.Status,
            item.StartsAt, item.EndsAt, item.AutoRenewEnabled, item.CreatedAt);

    private static AdminPaymentResponse ToResponse(AdminPaymentItem item) =>
        new(item.Id, item.UserId, item.UserEmail, item.SubscriptionId, item.AmountKobo,
            item.Currency, item.Provider, item.ProviderReference, item.ProviderTransactionId,
            item.Status, item.CreatedAt, item.VerifiedAt);

    private static AdminSubscriptionPlanResponse ToResponse(AdminSubscriptionPlanItem item) =>
        new(item.Id, item.Name, item.AmountKobo, item.DurationDays, item.IsActive);

    private static AdminDashboardResponse ToResponse(AdminDashboardItem item) =>
        new(item.TotalUsers, item.DisabledUsers, item.ActiveListings, item.SuspendedListings,
            item.OpenReports, item.ActiveSubscriptions, item.SuccessfulPayments,
            item.SuccessfulPaymentAmountKobo);

    private static AdminAuditLogResponse ToResponse(AdminAuditLogItem item) =>
        new(item.Id, item.ActorUserId, item.ActorEmail, item.Action, item.TargetType,
            item.TargetId, item.Reason, item.CreatedAt);

    private static ProblemDetails ToProblem(IReadOnlyList<AdminError>? errors) =>
        new()
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Administrative action conflict",
            Detail = errors?.FirstOrDefault()?.Description ?? "The action conflicts with the current resource state."
        };

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<AdminError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["admin"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
