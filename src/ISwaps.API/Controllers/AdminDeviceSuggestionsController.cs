using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Devices;
using ISwaps.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/v1/admin/device-suggestions")]
public sealed class AdminDeviceSuggestionsController(IDeviceCatalogueService catalogueService) : ControllerBase
{
    /// <summary>Lists model suggestions for administrator review.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<DeviceModelSuggestionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<DeviceModelSuggestionResponse>>> GetAll(
        [FromQuery] DeviceModelSuggestionStatus? status,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await catalogueService.GetSuggestionsAsync(status, page, pageSize, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Approves a pending suggestion and adds or links its model in the catalogue.</summary>
    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType<DeviceModelSuggestionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DeviceModelSuggestionResponse>> Approve(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var administratorId))
        {
            return Unauthorized();
        }

        var result = await catalogueService.ApproveSuggestionAsync(id, administratorId, cancellationToken);
        return result.Status switch
        {
            CatalogueOperationStatus.Succeeded => Ok(ToResponse(result.Value!)),
            CatalogueOperationStatus.NotFound => NotFound(),
            _ => Conflict(ToProblem(result.Errors))
        };
    }

    /// <summary>Rejects a pending model suggestion.</summary>
    [HttpPost("{id:guid}/reject")]
    [ProducesResponseType<DeviceModelSuggestionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DeviceModelSuggestionResponse>> Reject(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var administratorId))
        {
            return Unauthorized();
        }

        var result = await catalogueService.RejectSuggestionAsync(id, administratorId, cancellationToken);
        return result.Status switch
        {
            CatalogueOperationStatus.Succeeded => Ok(ToResponse(result.Value!)),
            CatalogueOperationStatus.NotFound => NotFound(),
            _ => Conflict(ToProblem(result.Errors))
        };
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    private static PagedResponse<DeviceModelSuggestionResponse> ToResponse(
        CataloguePage<DeviceModelSuggestionItem> page) =>
        new(page.Items.Select(ToResponse).ToArray(), page.Page, page.PageSize, page.TotalCount);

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
            Title = "Suggestion conflict",
            Detail = errors?.FirstOrDefault()?.Description ?? "The suggestion cannot be reviewed in its current state."
        };

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<CatalogueError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["catalogue"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
