using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Conversations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class ConversationsController(
    IConversationService conversationService,
    IConversationMessagePublisher messagePublisher) : ControllerBase
{
    /// <summary>Starts or returns the existing conversation for a listing and participant pair.</summary>
    [HttpPost("conversations")]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ConversationResponse>> Create(
        CreateConversationRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.CreateAsync(
            userId, request.ListingId, request.RecipientUserId, cancellationToken);
        if (result.Status != ConversationOperationStatus.Succeeded)
        {
            return ToErrorResult<ConversationItem, ConversationResponse>(result);
        }

        var response = ToResponse(result.Value!);
        if (result.ResourceCreated)
        {
            Response.Headers.Location = $"/api/v1/conversations/{response.Id}";
            return StatusCode(StatusCodes.Status201Created, response);
        }

        return Ok(response);
    }

    /// <summary>Lists conversations in which the signed-in user participates.</summary>
    [HttpGet("conversations")]
    [ProducesResponseType<ConversationPageResponse<ConversationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ConversationPageResponse<ConversationResponse>>> GetAll(
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.GetAllAsync(userId, page, pageSize, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? Ok(new ConversationPageResponse<ConversationResponse>(
                result.Value!.Items.Select(ToResponse).ToArray(),
                result.Value.Page,
                result.Value.PageSize,
                result.Value.TotalCount))
            : ToErrorResult<ConversationPage<ConversationItem>, ConversationPageResponse<ConversationResponse>>(result);
    }

    /// <summary>Gets one conversation's listing context and participant summary.</summary>
    [HttpGet("conversations/{id:guid}")]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConversationResponse>> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.GetAsync(userId, id, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : ToErrorResult<ConversationItem, ConversationResponse>(result);
    }

    /// <summary>Gets paginated message history for a conversation participant.</summary>
    [HttpGet("conversations/{id:guid}/messages")]
    [ProducesResponseType<ConversationPageResponse<ConversationMessageResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ConversationPageResponse<ConversationMessageResponse>>> GetMessages(
        Guid id,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.GetMessagesAsync(
            userId, id, page, pageSize, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? Ok(new ConversationPageResponse<ConversationMessageResponse>(
                result.Value!.Items.Select(ToResponse).ToArray(),
                result.Value.Page,
                result.Value.PageSize,
                result.Value.TotalCount))
            : ToErrorResult<ConversationMessagePage, ConversationPageResponse<ConversationMessageResponse>>(result);
    }

    /// <summary>Persists a message, then publishes it to connected participants.</summary>
    [HttpPost("conversations/{id:guid}/messages")]
    [ProducesResponseType<ConversationMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ConversationMessageResponse>> SendMessage(
        Guid id,
        SendConversationMessageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.SendMessageAsync(
            userId, id, request.Body, cancellationToken);
        if (result.Status != ConversationOperationStatus.Succeeded)
        {
            return ToErrorResult<ConversationMessageItem, ConversationMessageResponse>(result);
        }

        await messagePublisher.PublishAsync(result.Value!, cancellationToken);
        return Ok(ToResponse(result.Value!));
    }

    /// <summary>Marks all incoming messages in a conversation as read.</summary>
    [HttpPatch("conversations/{id:guid}/read")]
    [ProducesResponseType<ConversationReadReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConversationReadReceiptResponse>> MarkRead(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.MarkReadAsync(userId, id, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? Ok(new ConversationReadReceiptResponse(result.Value!.MessagesMarkedRead))
            : ToErrorResult<ConversationReadReceipt, ConversationReadReceiptResponse>(result);
    }

    /// <summary>Reports a conversation and the other participant to moderation.</summary>
    [HttpPost("conversations/{id:guid}/report")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Report(
        Guid id,
        ReportConversationRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await conversationService.ReportAsync(
            userId, id, request.Reason, request.Explanation, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? NoContent()
            : ToErrorActionResult(result);
    }

    /// <summary>Blocks another account, preventing new conversations and messages in existing ones.</summary>
    [HttpPost("users/{userId:guid}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Block(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var blockerUserId))
        {
            return Unauthorized();
        }

        var result = await conversationService.BlockAsync(blockerUserId, userId, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? NoContent()
            : ToErrorActionResult(result);
    }

    /// <summary>Removes the signed-in user's block on another account.</summary>
    [HttpDelete("users/{userId:guid}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unblock(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var blockerUserId))
        {
            return Unauthorized();
        }

        var result = await conversationService.UnblockAsync(blockerUserId, userId, cancellationToken);
        return result.Status == ConversationOperationStatus.Succeeded
            ? NoContent()
            : ToErrorActionResult(result);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private ActionResult<TResponse> ToErrorResult<TValue, TResponse>(ConversationResult<TValue> result) =>
        new ActionResult<TResponse>(ToErrorActionResult(result));

    private ActionResult ToErrorActionResult<TValue>(ConversationResult<TValue> result)
    {
        var error = result.Errors?.FirstOrDefault();
        return result.Status switch
        {
            ConversationOperationStatus.NotFound => NotFound(),
            ConversationOperationStatus.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden,
                ToProblem(result, StatusCodes.Status403Forbidden)),
            ConversationOperationStatus.Conflict => Conflict(
                ToProblem(result, StatusCodes.Status409Conflict)),
            ConversationOperationStatus.RateLimited => StatusCode(
                StatusCodes.Status429TooManyRequests,
                ToProblem(result, StatusCodes.Status429TooManyRequests)),
            _ => BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    [error?.Code ?? "conversation"] =
                        [error?.Description ?? "The request is invalid."]
                }))
        };
    }

    private static ProblemDetails ToProblem<T>(
        ConversationResult<T> result,
        int status) =>
        new()
        {
            Status = status,
            Title = status switch
            {
                StatusCodes.Status403Forbidden => "Conversation action forbidden",
                StatusCodes.Status429TooManyRequests => "Conversation rate limit exceeded",
                _ => "Conversation operation conflict"
            },
            Detail = result.Errors?.FirstOrDefault()?.Description
                ?? "The conversation operation could not be completed."
        };

    private static ConversationResponse ToResponse(ConversationItem item) =>
        new(item.Id, item.ListingId, item.OtherParticipantId, item.OtherParticipantName,
            item.BrandName, item.ModelName, item.CreatedAt, item.UnreadCount);

    private static ConversationMessageResponse ToResponse(ConversationMessageItem item) =>
        new(item.Id, item.ConversationId, item.SenderUserId, item.Body, item.CreatedAt, item.ReadAt);
}
