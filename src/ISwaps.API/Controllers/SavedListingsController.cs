using System.Security.Claims;
using System.Linq;
using ISwaps.Application.Abstractions.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/saved-listings")]
public sealed class SavedListingsController(IListingService listingService) : ControllerBase
{
    /// <summary>Saves a currently public listing for the signed-in user.</summary>
    [HttpPost("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Save(
        Guid listingId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await listingService.SaveAsync(userId, listingId, cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? NoContent()
            : ToFailure(result);
    }

    /// <summary>Removes a listing from the signed-in user's saved listings.</summary>
    [HttpDelete("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Unsave(
        Guid listingId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await listingService.UnsaveAsync(userId, listingId, cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? NoContent()
            : ToFailure(result);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private IActionResult ToFailure(ListingResult<bool> result)
    {
        var detail = result.Errors?.FirstOrDefault()?.Description
            ?? "The saved-listing operation could not be completed.";
        return result.Status switch
        {
            ListingOperationStatus.NotFound => NotFound(),
            ListingOperationStatus.Forbidden => Forbid(),
            ListingOperationStatus.InvalidInput => BadRequest(new ValidationProblemDetails(
                result.Errors is null || result.Errors.Count == 0
                    ? new Dictionary<string, string[]> { ["listing"] = [detail] }
                    : result.Errors.GroupBy(error => error.Code)
                        .ToDictionary(
                            group => group.Key,
                            group => group.Select(error => error.Description).ToArray()))),
            ListingOperationStatus.Conflict => Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Saved-listing conflict",
                Detail = detail
            }),
            ListingOperationStatus.StorageUnavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new ProblemDetails
                {
                    Status = StatusCodes.Status503ServiceUnavailable,
                    Title = "Saved-listing service unavailable",
                    Detail = detail
                }),
            _ => Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                detail: "The saved-listing operation failed unexpectedly.")
        };
    }
}
