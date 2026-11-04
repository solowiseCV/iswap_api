using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class SwapMatchesController(ISwapMatchingService matchingService) : ControllerBase
{
    /// <summary>Returns deduplicated compatible listings for the signed-in user's active swap listings.</summary>
    [HttpGet("matches")]
    [ProducesResponseType<ListingPageResponse<SwapMatchResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingPageResponse<SwapMatchResponse>>> GetMatches(
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await matchingService.GetMatchesAsync(ownerId, null, page, pageSize, cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Returns compatible public listings for an owned active listing.</summary>
    [HttpGet("listings/{listingId:guid}/matches")]
    [ProducesResponseType<ListingPageResponse<SwapMatchResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingPageResponse<SwapMatchResponse>>> GetListingMatches(
        Guid listingId,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await matchingService.GetMatchesAsync(
            ownerId, listingId, page, pageSize, cancellationToken);
        return result.Status switch
        {
            ListingOperationStatus.Succeeded => Ok(ToResponse(result.Value!)),
            ListingOperationStatus.NotFound => NotFound(),
            ListingOperationStatus.Conflict => Conflict(ToProblem(result.Errors)),
            _ => BadRequest(ToValidationProblem(result.Errors))
        };
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static ListingPageResponse<SwapMatchResponse> ToResponse(ListingPage<SwapMatchItem> page) =>
        new(
            page.Items.Select(item => new SwapMatchResponse(
                item.ListingId,
                item.DeviceModelId,
                item.BrandName,
                item.ModelName,
                item.Intent,
                item.Condition,
                item.Storage,
                item.State,
                item.City,
                item.AskingPriceKobo,
                item.Category,
                item.CompatibilityScore)).ToArray(),
            page.Page,
            page.PageSize,
            page.TotalCount);

    private static ProblemDetails ToProblem(IReadOnlyList<ListingError>? errors) =>
        new()
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Listing is not matchable",
            Detail = errors?.FirstOrDefault()?.Description
                ?? "Only active listings with swap preferences can have matches."
        };

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<ListingError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["matches"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
