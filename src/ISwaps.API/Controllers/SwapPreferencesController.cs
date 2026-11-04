using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class SwapPreferencesController(ISwapPreferenceService preferenceService) : ControllerBase
{
    /// <summary>Adds a desired-device preference to an owned listing.</summary>
    [HttpPost("listings/{listingId:guid}/preferences")]
    [ProducesResponseType<ListingPreferenceResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingPreferenceResponse>> Add(
        Guid listingId,
        ListingPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await preferenceService.AddAsync(
            ownerId, listingId, request.ToInput(), cancellationToken);
        if (result.Status != ListingOperationStatus.Succeeded)
        {
            return ToErrorResult<ListingPreferenceResponse>(result.Status, result.Errors);
        }

        var response = ToResponse(result.Value!);
        return Created($"/api/v1/preferences/{response.Id}", response);
    }

    /// <summary>Updates an owned swap preference.</summary>
    [HttpPut("preferences/{id:guid}")]
    [ProducesResponseType<ListingPreferenceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingPreferenceResponse>> Update(
        Guid id,
        ListingPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await preferenceService.UpdateAsync(
            ownerId, id, request.ToInput(), cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : ToErrorResult<ListingPreferenceResponse>(result.Status, result.Errors);
    }

    /// <summary>Deletes an owned swap preference.</summary>
    [HttpDelete("preferences/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await preferenceService.DeleteAsync(ownerId, id, cancellationToken);
        return result.Status switch
        {
            ListingOperationStatus.Succeeded => NoContent(),
            ListingOperationStatus.NotFound => NotFound(),
            ListingOperationStatus.InvalidInput => BadRequest(ToValidationProblem(result.Errors)),
            _ => Conflict(ToProblem(result.Errors))
        };
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private ActionResult<T> ToErrorResult<T>(
        ListingOperationStatus status,
        IReadOnlyList<ListingError>? errors) =>
        status switch
        {
            ListingOperationStatus.NotFound => NotFound(),
            ListingOperationStatus.Conflict => Conflict(ToProblem(errors)),
            ListingOperationStatus.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden,
                ToProblem(errors, StatusCodes.Status403Forbidden)),
            _ => BadRequest(ToValidationProblem(errors))
        };

    private static ListingPreferenceResponse ToResponse(ListingPreferenceItem item) =>
        new(
            item.Id,
            item.DesiredBrandId,
            item.DesiredModelId,
            item.StoragePreference,
            item.MinimumCondition,
            item.MaximumAmountOwnerWillAddKobo,
            item.AmountOwnerExpectsToReceiveKobo,
            item.Notes);

    private static ProblemDetails ToProblem(
        IReadOnlyList<ListingError>? errors,
        int status = StatusCodes.Status409Conflict) =>
        new()
        {
            Status = status,
            Title = status == StatusCodes.Status403Forbidden
                ? "Swap preference operation not allowed"
                : "Swap preference conflict",
            Detail = errors?.FirstOrDefault()?.Description
                ?? "The swap preference operation could not be completed."
        };

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<ListingError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["preference"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
