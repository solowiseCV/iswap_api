using System.ComponentModel.DataAnnotations;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/devices")]
public sealed class DevicesController(IDeviceCatalogueService catalogueService) : ControllerBase
{
    /// <summary>Searches active device brands.</summary>
    [HttpGet("brands")]
    [ProducesResponseType<PagedResponse<DeviceBrandResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<DeviceBrandResponse>>> GetBrands(
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await catalogueService.GetBrandsAsync(search, page, pageSize, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Searches active device models, optionally filtered by brand.</summary>
    [HttpGet("models")]
    [ProducesResponseType<PagedResponse<DeviceModelResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<DeviceModelResponse>>> GetModels(
        [FromQuery] Guid? brandId,
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await catalogueService.GetModelsAsync(brandId, search, page, pageSize, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Gets one model from the active catalogue.</summary>
    [HttpGet("models/{id:guid}")]
    [ProducesResponseType<DeviceModelResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeviceModelResponse>> GetModel(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.GetModelAsync(id, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : NotFound();
    }

    private static PagedResponse<DeviceBrandResponse> ToResponse(CataloguePage<DeviceBrandItem> page) =>
        new(page.Items.Select(ToResponse).ToArray(), page.Page, page.PageSize, page.TotalCount);

    private static PagedResponse<DeviceModelResponse> ToResponse(CataloguePage<DeviceModelItem> page) =>
        new(page.Items.Select(ToResponse).ToArray(), page.Page, page.PageSize, page.TotalCount);

    private static DeviceBrandResponse ToResponse(DeviceBrandItem item) =>
        new(item.Id, item.Name, item.Slug, item.IsActive);

    private static DeviceModelResponse ToResponse(DeviceModelItem item) =>
        new(item.Id, item.BrandId, item.BrandName, item.Name, item.Slug, item.Specifications);

    private static ValidationProblemDetails ToValidationProblem(IReadOnlyList<CatalogueError>? errors) =>
        new(errors is null || errors.Count == 0
            ? new Dictionary<string, string[]> { ["catalogue"] = ["The request is invalid."] }
            : errors.GroupBy(error => error.Code)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
}
