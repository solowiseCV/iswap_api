using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Subscriptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class SubscriptionsController(ISubscriptionService subscriptionService) : ControllerBase
{
    /// <summary>Lists active subscription plans and their server-configured prices.</summary>
    [HttpGet("subscriptions/plans")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<SubscriptionPlanResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SubscriptionPlanResponse>>> GetPlans(
        CancellationToken cancellationToken)
    {
        var plans = await subscriptionService.GetPlansAsync(cancellationToken);
        return Ok(plans.Select(plan => new SubscriptionPlanResponse(
            plan.Id, plan.Name, plan.AmountKobo, plan.Currency, plan.DurationDays)).ToArray());
    }

    /// <summary>Gets the signed-in user's current paid subscription.</summary>
    [HttpGet("subscriptions/me")]
    [Authorize]
    [ProducesResponseType<CurrentSubscriptionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CurrentSubscriptionResponse>> GetCurrent(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var subscription = await subscriptionService.GetCurrentAsync(userId, cancellationToken);
        return subscription is null
            ? NotFound()
            : Ok(new CurrentSubscriptionResponse(
                subscription.Id,
                subscription.PlanName,
                subscription.AmountKobo,
                subscription.Currency,
                subscription.Status,
                subscription.StartsAt,
                subscription.EndsAt,
                subscription.AutoRenewEnabled,
                subscription.LastPaymentFailedAt));
    }

    /// <summary>Initializes a Paystack checkout; recurring billing is enabled only with explicit consent.</summary>
    [HttpPost("subscriptions/initialize")]
    [Authorize]
    [ProducesResponseType<InitializeSubscriptionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<InitializeSubscriptionResponse>> Initialize(
        InitializeSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await subscriptionService.InitializePaymentAsync(
            userId,
            request.PlanId,
            request.ConsentToAutoRenew,
            cancellationToken);
        return result.Status == SubscriptionOperationStatus.Succeeded
            ? Ok(new InitializeSubscriptionResponse(
                result.Value!.AuthorizationUrl, result.Value.Reference))
            : ToErrorResult<SubscriptionPaymentInitialization, InitializeSubscriptionResponse>(result);
    }

    /// <summary>Verifies a Paystack transaction server-to-server and activates the linked subscription on success.</summary>
    [HttpPost("subscriptions/verify")]
    [Authorize]
    [ProducesResponseType<VerifySubscriptionPaymentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<VerifySubscriptionPaymentResponse>> Verify(
        VerifySubscriptionPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await subscriptionService.VerifyPaymentAsync(
            userId, request.Reference, cancellationToken);
        return result.Status == SubscriptionOperationStatus.Succeeded
            ? Ok(new VerifySubscriptionPaymentResponse(
                result.Value!.Reference,
                result.Value.Status,
                result.Value.StartsAt,
                result.Value.EndsAt))
            : ToErrorResult<SubscriptionPaymentVerification, VerifySubscriptionPaymentResponse>(result);
    }

    /// <summary>Cancels Paystack automatic renewal while keeping the paid subscription active until its end date.</summary>
    [HttpPost("subscriptions/cancel-renewal")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CancelRenewal(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await subscriptionService.CancelRenewalAsync(userId, cancellationToken);
        return result.Status == SubscriptionOperationStatus.Succeeded
            ? NoContent()
            : ToErrorResult(result);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private ActionResult<TResponse> ToErrorResult<TValue, TResponse>(
        SubscriptionResult<TValue> result) =>
        result.Status switch
        {
            SubscriptionOperationStatus.NotFound => NotFound(),
            SubscriptionOperationStatus.InvalidInput => BadRequest(ToValidationProblem(result)),
            SubscriptionOperationStatus.Conflict => Conflict(ToProblem(result)),
            SubscriptionOperationStatus.Unavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable, ToProblem(result, StatusCodes.Status503ServiceUnavailable)),
            _ => BadRequest(ToValidationProblem(result))
        };

    private IActionResult ToErrorResult(SubscriptionResult<bool> result) =>
        result.Status switch
        {
            SubscriptionOperationStatus.NotFound => NotFound(),
            SubscriptionOperationStatus.Conflict => Conflict(ToProblem(result)),
            SubscriptionOperationStatus.Unavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable, ToProblem(result, StatusCodes.Status503ServiceUnavailable)),
            _ => BadRequest(ToValidationProblem(result))
        };

    private static ProblemDetails ToProblem<T>(
        SubscriptionResult<T> result,
        int status = StatusCodes.Status409Conflict)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status == StatusCodes.Status503ServiceUnavailable
                ? "Subscription service unavailable"
                : "Subscription operation conflict",
            Detail = result.ErrorDescription ?? "The subscription operation could not be completed."
        };
        if (!string.IsNullOrWhiteSpace(result.ErrorCode))
        {
            problem.Extensions["code"] = result.ErrorCode;
        }

        return problem;
    }

    private static ValidationProblemDetails ToValidationProblem<T>(SubscriptionResult<T> result) =>
        new(new Dictionary<string, string[]>
        {
            [result.ErrorCode ?? "subscription"] =
                [result.ErrorDescription ?? "The request is invalid."]
        });
}
