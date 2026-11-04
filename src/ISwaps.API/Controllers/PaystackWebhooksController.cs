using ISwaps.Application.Abstractions.Subscriptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/webhooks/paystack")]
public sealed class PaystackWebhooksController(ISubscriptionService subscriptionService) : ControllerBase
{
    /// <summary>Validates and idempotently processes signed Paystack payment and subscription events.</summary>
    [HttpPost]
    [Consumes("application/json")]
    [RequestSizeLimit(1_048_576)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var signature = Request.Headers["x-paystack-signature"].FirstOrDefault();
        var result = await subscriptionService.ProcessWebhookAsync(
            buffer.ToArray(), signature, cancellationToken);
        return result.Status switch
        {
            SubscriptionOperationStatus.Succeeded => Ok(),
            SubscriptionOperationStatus.InvalidSignature => Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid webhook signature"
            }),
            SubscriptionOperationStatus.InvalidInput => BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    [result.ErrorCode ?? "webhook"] =
                        [result.ErrorDescription ?? "The webhook payload is invalid."]
                })),
            SubscriptionOperationStatus.Unavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new ProblemDetails
                {
                    Status = StatusCodes.Status503ServiceUnavailable,
                    Title = "Webhook processing unavailable",
                    Detail = result.ErrorDescription
                }),
            _ => Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Webhook could not be applied",
                Detail = result.ErrorDescription
            })
        };
    }
}
