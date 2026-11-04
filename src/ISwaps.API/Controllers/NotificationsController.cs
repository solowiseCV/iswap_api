using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/notifications")]
public sealed class NotificationsController(INotificationService notificationService) : ControllerBase
{
    /// <summary>Lists the signed-in user's notifications, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<NotificationPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<NotificationPageResponse>> Get(
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await notificationService.GetAsync(userId, page, pageSize, cancellationToken);
        if (result.Status == NotificationOperationStatus.Succeeded)
        {
            return Ok(NotificationContractMapper.ToResponse(result.Value!));
        }

        return BadRequest(new ValidationProblemDetails(
            new Dictionary<string, string[]>
            {
                ["pagination"] = ["Page must be positive and page size must be between 1 and 100."]
            }));
    }

    /// <summary>Marks one of the signed-in user's notifications as read.</summary>
    [HttpPatch("{id:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await notificationService.MarkReadAsync(userId, id, cancellationToken);
        return result.Status == NotificationOperationStatus.Succeeded
            ? NoContent()
            : NotFound();
    }

    /// <summary>Marks all of the signed-in user's unread notifications as read.</summary>
    [HttpPatch("read-all")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    public async Task<ActionResult<int>> MarkAllRead(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return Ok(await notificationService.MarkAllReadAsync(userId, cancellationToken));
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}
