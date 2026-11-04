using System.ComponentModel.DataAnnotations;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/v1/admin/device-models")]
public sealed class AdminDeviceModelsController(IDeviceCatalogueService catalogueService) : ControllerBase
{
    /// <summary>Lists all catalogue models, including those under inactive brands.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<DeviceModelResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<DeviceModelResponse>>> GetAll(
        [FromQuery] Guid? brandId,
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await catalogueService.GetAdminModelsAsync(
            brandId,
            search,
            page,
            pageSize,
            cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Gets a catalogue model, including models under inactive brands.</summary>
    [HttpGet("{id:guid}", Name = "GetDeviceModelById")]
    [ProducesResponseType<DeviceModelResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeviceModelResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.GetAdminModelAsync(id, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : NotFound();
    }

    /// <summary>Adds a model to the approved catalogue.</summary>
    [HttpPost]
    [ProducesResponseType<DeviceModelResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeviceModelResponse>> Create(
        CreateDeviceModelRequest request,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.CreateModelAsync(
            request.BrandId,
            request.Name,
            request.Specifications,
            cancellationToken);
        if (result.Status == CatalogueOperationStatus.NotFound)
        {
            return NotFound();
        }

        if (result.Status == CatalogueOperationStatus.Conflict)
        {
            return Conflict(ToProblem(result.Errors));
        }

        if (result.Status != CatalogueOperationStatus.Succeeded)
        {
            return BadRequest(ToValidationProblem(result.Errors));
        }

        var response = ToResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Updates a catalogue model.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<DeviceModelResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeviceModelResponse>> Update(
        Guid id,
        UpdateDeviceModelRequest request,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.UpdateModelAsync(
            id,
            request.BrandId,
            request.Name,
            request.Specifications,
            cancellationToken);
        return result.Status switch
        {
            CatalogueOperationStatus.Succeeded => Ok(ToResponse(result.Value!)),
            CatalogueOperationStatus.NotFound => NotFound(),
            CatalogueOperationStatus.Conflict => Conflict(ToProblem(result.Errors)),
            _ => BadRequest(ToValidationProblem(result.Errors))
        };
    }

    /// <summary>Deletes a model that is not referenced by existing device records.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await catalogueService.DeleteModelAsync(id, cancellationToken);
        return result.Status switch
        {
            CatalogueOperationStatus.Succeeded => NoContent(),
            CatalogueOperationStatus.NotFound => NotFound(),
            _ => Conflict(ToProblem(result.Errors))
        };
    }

    private static DeviceModelResponse ToResponse(DeviceModelItem item) =>
        new(item.Id, item.BrandId, item.BrandName, item.Name, item.Slug, item.Specifications);

    private static PagedResponse<DeviceModelResponse> ToResponse(CataloguePage<DeviceModelItem> page) =>
        new(page.Items.Select(ToResponse).ToArray(), page.Page, page.PageSize, page.TotalCount);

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
