using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/users/me/saved-listings")]
public sealed class MySavedListingsController(IListingService listingService) : ControllerBase
{
    /// <summary>Lists the signed-in user's saved listings that remain publicly available.</summary>
    [HttpGet]
    [ProducesResponseType<ListingPageResponse<ListingResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ListingPageResponse<ListingResponse>>> Get(
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var result = await listingService.GetSavedListingsAsync(
            userId, page, pageSize, cancellationToken);
        if (result.Status == ListingOperationStatus.Succeeded)
        {
            return Ok(ListingContractMapper.ToResponse(result.Value!));
        }

        if (result.Status == ListingOperationStatus.InvalidInput)
        {
            var errors = result.Errors is null || result.Errors.Count == 0
                ? new Dictionary<string, string[]> { ["pagination"] = ["The page or page size is invalid."] }
                : result.Errors.GroupBy(error => error.Code)
                    .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
            return BadRequest(new ValidationProblemDetails(errors));
        }

        return Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            detail: "The saved-listings query failed unexpectedly.");
    }
}
