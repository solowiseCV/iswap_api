using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Listings;
using ISwaps.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Route("api/v1/listings")]
public sealed class ListingsController(IListingService listingService) : ControllerBase
{
    /// <summary>Searches active, unexpired listings.</summary>
    [HttpGet]
    [HttpGet("search")]
    [AllowAnonymous]
    [ProducesResponseType<ListingPageResponse<ListingResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingPageResponse<ListingResponse>>> GetPublicListings(
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery, MaxLength(100)] string? state,
        [FromQuery, MaxLength(100)] string? city,
        [FromQuery] Guid? brandId,
        [FromQuery] Guid? modelId,
        [FromQuery] ListingIntent? intent,
        [FromQuery] DeviceCondition? condition,
        [FromQuery, MaxLength(50)] string? storage,
        [FromQuery, Range(0, long.MaxValue)] long? minimumPriceKobo,
        [FromQuery, Range(0, long.MaxValue)] long? maximumPriceKobo,
        [FromQuery] bool? swapAvailable,
        [FromQuery] ListingSortOrder sortOrder = ListingSortOrder.Newest,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await listingService.GetPublicListingsAsync(
            search,
            state,
            city,
            brandId,
            modelId,
            intent,
            condition,
            storage,
            minimumPriceKobo,
            maximumPriceKobo,
            swapAvailable,
            sortOrder,
            page,
            pageSize,
            cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ListingContractMapper.ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Gets an active public listing or any listing owned by the signed-in user.</summary>
    [HttpGet("{id:guid}", Name = nameof(GetById))]
    [AllowAnonymous]
    [ProducesResponseType<ListingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ListingResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var viewerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : (Guid?)null;
        var result = await listingService.GetAsync(id, viewerId, cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ListingContractMapper.ToResponse(result.Value!))
            : NotFound();
    }

    /// <summary>Creates a listing in draft status.</summary>
    [HttpPost]
    [Authorize]
    [ProducesResponseType<ListingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ListingResponse>> Create(
        CreateListingRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.CreateAsync(
            ownerId,
            request.DeviceModelId,
            request.Intent,
            request.Condition,
            request.Storage,
            request.Colour,
            request.NetworkStatus,
            request.BatteryHealthPercentage,
            request.AskingPriceKobo,
            request.Description,
            request.State,
            request.City,
            request.ConditionDisclosure?.ToDomain(),
            request.SwapPreferences.Select(preference => preference.ToInput()).ToArray(),
            cancellationToken);

        if (result.Status != ListingOperationStatus.Succeeded)
        {
            return ToErrorResult<ListingResponse>(result.Status, result.Errors);
        }

        var response = ListingContractMapper.ToResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Updates an owned listing and replaces its swap preferences.</summary>
    [HttpPut("{id:guid}")]
    [Authorize]
    [ProducesResponseType<ListingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingResponse>> Update(
        Guid id,
        UpdateListingRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.UpdateAsync(
            ownerId,
            id,
            request.DeviceModelId,
            request.Intent,
            request.Condition,
            request.Storage,
            request.Colour,
            request.NetworkStatus,
            request.BatteryHealthPercentage,
            request.AskingPriceKobo,
            request.Description,
            request.State,
            request.City,
            request.ConditionDisclosure?.ToDomain(),
            request.SwapPreferences.Select(preference => preference.ToInput()).ToArray(),
            cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ListingContractMapper.ToResponse(result.Value!))
            : ToErrorResult<ListingResponse>(result.Status, result.Errors);
    }

    /// <summary>Removes an owned listing from discovery without deleting its history.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.RemoveAsync(ownerId, id, cancellationToken);
        return result.Status switch
        {
            ListingOperationStatus.Succeeded => NoContent(),
            ListingOperationStatus.NotFound => NotFound(),
            _ => Conflict(ToProblem(result.Errors))
        };
    }

    /// <summary>Changes an owned listing's lifecycle status.</summary>
    [HttpPatch("{id:guid}/status")]
    [Authorize]
    [ProducesResponseType<ListingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingResponse>> ChangeStatus(
        Guid id,
        ChangeListingStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.ChangeStatusAsync(ownerId, id, request.Status, cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ListingContractMapper.ToResponse(result.Value!))
            : ToErrorResult<ListingResponse>(result.Status, result.Errors);
    }

    /// <summary>Issues a short-lived, listing-bound Cloudinary upload signature.</summary>
    [HttpPost("{id:guid}/images/upload-signature")]
    [Authorize]
    [ProducesResponseType<ListingImageUploadSignatureResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ListingImageUploadSignatureResponse>> CreateImageUploadSignature(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.CreateImageUploadSignatureAsync(ownerId, id, cancellationToken);
        return result.Status == ListingOperationStatus.Succeeded
            ? Ok(ListingContractMapper.ToResponse(result.Value!))
            : ToErrorResult<ListingImageUploadSignatureResponse>(result.Status, result.Errors);
    }

    /// <summary>Verifies and attaches a completed Cloudinary upload to an owned listing.</summary>
    [HttpPost("{id:guid}/images")]
    [Authorize]
    [ProducesResponseType<ListingImageResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ListingImageResponse>> AttachImage(
        Guid id,
        AttachListingImageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.AttachImageAsync(
            ownerId,
            id,
            request.PublicId,
            request.Version,
            request.Signature,
            request.Format,
            request.Bytes,
            cancellationToken);
        if (result.Status != ListingOperationStatus.Succeeded)
        {
            return ToErrorResult<ListingImageResponse>(result.Status, result.Errors);
        }

        var response = new ListingImageResponse(
            result.Value!.Id,
            result.Value.ImageUrl,
            result.Value.DisplayOrder);
        return CreatedAtAction(nameof(GetById), new { id }, response);
    }

    /// <summary>Deletes an owned listing image from Cloudinary and the listing.</summary>
    [HttpDelete("{id:guid}/images/{imageId:guid}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DeleteImage(
        Guid id,
        Guid imageId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var ownerId))
        {
            return Unauthorized();
        }

        var result = await listingService.DeleteImageAsync(ownerId, id, imageId, cancellationToken);
        return result.Status switch
        {
            ListingOperationStatus.Succeeded => NoContent(),
            ListingOperationStatus.NotFound => NotFound(),
            ListingOperationStatus.StorageUnavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                ToProblem(result.Errors, StatusCodes.Status503ServiceUnavailable)),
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
            ListingOperationStatus.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden,
                ToProblem(errors, StatusCodes.Status403Forbidden)),
            ListingOperationStatus.Conflict => Conflict(ToProblem(errors)),
            ListingOperationStatus.StorageUnavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                ToProblem(errors, StatusCodes.Status503ServiceUnavailable)),
            _ => BadRequest(ToValidationProblem(errors))
        };

    private static ProblemDetails ToProblem(
        IReadOnlyList<ListingError>? errors,
        int status = StatusCodes.Status409Conflict) =>
        new()
        {
            Status = status,
            Title = status switch
            {
                StatusCodes.Status403Forbidden => "Listing operation not allowed",
                StatusCodes.Status503ServiceUnavailable => "Image storage unavailable",
                _ => "Listing conflict"
            },
            Detail = errors?.FirstOrDefault()?.Description ?? "The listing operation could not be completed."
        };

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<ListingError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["listing"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
