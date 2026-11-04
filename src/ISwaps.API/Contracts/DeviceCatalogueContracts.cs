using System.ComponentModel.DataAnnotations;
using ISwaps.Domain.Enums;

namespace ISwaps.API.Contracts;

/// <summary>Creates a catalogue brand.</summary>
public sealed record CreateDeviceBrandRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public required string Name { get; init; }
}

/// <summary>Updates a catalogue brand's name and visibility.</summary>
public sealed record UpdateDeviceBrandRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public required string Name { get; init; }

    public required bool IsActive { get; init; }
}

/// <summary>Creates a device model in the approved catalogue.</summary>
public sealed record CreateDeviceModelRequest
{
    [Required]
    public required Guid BrandId { get; init; }

    [Required, MinLength(1), MaxLength(160)]
    public required string Name { get; init; }

    public Dictionary<string, string> Specifications { get; init; } = [];
}

/// <summary>Updates a device model in the approved catalogue.</summary>
public sealed record UpdateDeviceModelRequest
{
    [Required]
    public required Guid BrandId { get; init; }

    [Required, MinLength(1), MaxLength(160)]
    public required string Name { get; init; }

    public Dictionary<string, string> Specifications { get; init; } = [];
}

/// <summary>Suggests a missing device model for an existing brand.</summary>
public sealed record CreateDeviceModelSuggestionRequest
{
    [Required]
    public required Guid BrandId { get; init; }

    [Required, MinLength(1), MaxLength(160)]
    public required string ModelName { get; init; }
}

/// <summary>A page of results and pagination metadata.</summary>
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>A manufacturer in the device catalogue.</summary>
public sealed record DeviceBrandResponse(Guid Id, string Name, string Slug, bool IsActive);

/// <summary>A device model in the approved catalogue.</summary>
public sealed record DeviceModelResponse(
    Guid Id,
    Guid BrandId,
    string BrandName,
    string Name,
    string Slug,
    IReadOnlyDictionary<string, string> Specifications);

/// <summary>A user-submitted device model awaiting or having completed review.</summary>
public sealed record DeviceModelSuggestionResponse(
    Guid Id,
    Guid BrandId,
    string BrandName,
    string ModelName,
    Guid SuggestedByUserId,
    DeviceModelSuggestionStatus Status,
    Guid? ReviewedByUserId,
    Guid? DeviceModelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt);
