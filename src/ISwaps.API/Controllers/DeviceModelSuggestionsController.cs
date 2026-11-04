using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/devices/suggestions")]
public sealed class DeviceModelSuggestionsController(IDeviceCatalogueService catalogueService) : ControllerBase
{
    /// <summary>Submits a missing device model for administrator review.</summary>
    [HttpPost]
    [ProducesResponseType<DeviceModelSuggestionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeviceModelSuggestionResponse>> Create(
        CreateDeviceModelSuggestionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await catalogueService.SuggestModelAsync(
            request.BrandId,
            userId,
            request.ModelName,
            cancellationToken);
        if (result.Status == CatalogueOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status == CatalogueOperationStatus.InvalidInput)
        {
            return BadRequest(ToValidationProblem(result.Errors));
        }

        if (result.Status != CatalogueOperationStatus.Succeeded)
        {
            return Conflict(ToProblem(result.Errors));
        }

        var response = ToResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Gets the status of a suggestion submitted by the signed-in user.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<DeviceModelSuggestionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeviceModelSuggestionResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await catalogueService.GetSuggestionAsync(id, userId, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : NotFound();
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static DeviceModelSuggestionResponse ToResponse(DeviceModelSuggestionItem item) =>
        new(
            item.Id,
            item.BrandId,
            item.BrandName,
            item.ModelName,
            item.SuggestedByUserId,
            item.Status,
            item.ReviewedByUserId,
            item.DeviceModelId,
            item.CreatedAt,
            item.ReviewedAt);

    private static ProblemDetails ToProblem(IReadOnlyList<CatalogueError>? errors) =>
        new()
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Catalogue conflict",
            Detail = errors?.FirstOrDefault()?.Description ?? "The operation conflicts with current catalogue data."
        };

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<CatalogueError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["catalogue"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
