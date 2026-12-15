using System.ComponentModel.DataAnnotations;
using ISwaps.API.Contracts;
using ISwaps.Application.Abstractions.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/v1/admin/device-brands")]
public sealed class AdminDeviceBrandsController(IDeviceCatalogueService catalogueService) : ControllerBase
{
    /// <summary>Lists all brands, including inactive brands.</summary> 
    [HttpGet]
    [ProducesResponseType<PagedResponse<DeviceBrandResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<DeviceBrandResponse>>> GetAll(
        [FromQuery, MaxLength(100)] string? search,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await catalogueService.GetAdminBrandsAsync(search, page, pageSize, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : BadRequest(ToValidationProblem(result.Errors));
    }

    /// <summary>Gets a brand, including inactive brands.</summary>
    [HttpGet("{id:guid}", Name = "GetDeviceBrandById")]
    [ProducesResponseType<DeviceBrandResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeviceBrandResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.GetBrandAsync(id, cancellationToken);
        return result.Status == CatalogueOperationStatus.Succeeded
            ? Ok(ToResponse(result.Value!))
            : NotFound();
    }

    /// <summary>Creates a brand.</summary>
    [HttpPost]
    [ProducesResponseType<DeviceBrandResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeviceBrandResponse>> Create(
        CreateDeviceBrandRequest request,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.CreateBrandAsync(request.Name, cancellationToken);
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

    /// <summary>Updates a brand's name and active state.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<DeviceBrandResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DeviceBrandResponse>> Update(
        Guid id,
        UpdateDeviceBrandRequest request,
        CancellationToken cancellationToken)
    {
        var result = await catalogueService.UpdateBrandAsync(
            id,
            request.Name,
            request.IsActive,
            cancellationToken);
        return result.Status switch
        {
            CatalogueOperationStatus.Succeeded => Ok(ToResponse(result.Value!)),
            CatalogueOperationStatus.NotFound => NotFound(),
            CatalogueOperationStatus.Conflict => Conflict(ToProblem(result.Errors)),
            _ => BadRequest(ToValidationProblem(result.Errors))
        };
    }

    /// <summary>Deletes an unused brand.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await catalogueService.DeleteBrandAsync(id, cancellationToken);
        return result.Status switch
        {
            CatalogueOperationStatus.Succeeded => NoContent(),
            CatalogueOperationStatus.NotFound => NotFound(),
            _ => Conflict(ToProblem(result.Errors))
        };
    }

    private static DeviceBrandResponse ToResponse(DeviceBrandItem item) =>
        new(item.Id, item.Name, item.Slug, item.IsActive);

    private static PagedResponse<DeviceBrandResponse> ToResponse(CataloguePage<DeviceBrandItem> page) =>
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
