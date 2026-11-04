using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/users/me/listings")]
public sealed class MyListingsController(IListingService listingService) : ControllerBase
{
    /// <summary>Lists all listings owned by the signed-in user, including drafts and removed history.</summary>
    [HttpGet]
    [ProducesResponseType<ListingPageResponse<ListingResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingPageResponse<ListingResponse>>> GetMine(
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.GetUserListingsAsync(ownerId, page, pageSize, cancellationToken);
        if (result.Status != ListingOperationStatus.Succeeded)
        {
            var errors = result.Errors is null || result.Errors.Count == 0
                ? new Dictionary<string, string[]> { ["listing"] = ["The request is invalid."] }
                : result.Errors.GroupBy(error => error.Code)
                    .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
            return BadRequest(new ValidationProblemDetails(errors));
        }

        return Ok(ListingContractMapper.ToResponse(result.Value!));
    }
}
