using System.ComponentModel.DataAnnotations;
using ISwaps.Domain.Enums;
using ISwaps.Domain.Entities;
using ISwaps.Application.Abstractions.Listings;

namespace ISwaps.API.Contracts;

/// <summary>Defines a desired device and terms for a swap.</summary>
public sealed record ListingPreferenceRequest
{
    public Guid? DesiredBrandId { get; init; }

    public Guid? DesiredModelId { get; init; }

    [MaxLength(50)]
    public string? StoragePreference { get; init; }

    public DeviceCondition? MinimumCondition { get; init; }

    [Range(0, long.MaxValue)]
    public long? MaximumAmountOwnerWillAddKobo { get; init; }

    [Range(0, long.MaxValue)]
    public long? AmountOwnerExpectsToReceiveKobo { get; init; }

    [MaxLength(1000)]
    public string? Notes { get; init; }

    public ListingPreferenceInput ToInput() =>
        new(
            DesiredBrandId,
            DesiredModelId,
            StoragePreference,
            MinimumCondition,
            MaximumAmountOwnerWillAddKobo,
            AmountOwnerExpectsToReceiveKobo,
            Notes);
}

/// <summary>Creates a smartphone listing in draft status.</summary>
public sealed record CreateListingRequest
{
    [Required]
    public required Guid DeviceModelId { get; init; }

    public required ListingIntent Intent { get; init; }

    public required DeviceCondition Condition { get; init; }

    [MaxLength(50)]
    public string? Storage { get; init; }

    [MaxLength(80)]
    public string? Colour { get; init; }

    public required NetworkStatus NetworkStatus { get; init; }

    [Range(0, 100)]
    public int? BatteryHealthPercentage { get; init; }

    [Range(0, long.MaxValue)]
    public long? AskingPriceKobo { get; init; }

    [Required, MinLength(1), MaxLength(4000)]
    public required string Description { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public required string State { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public required string City { get; init; }

    public ConditionDisclosureRequest? ConditionDisclosure { get; init; }

    [MaxLength(20)]
    public IReadOnlyList<ListingPreferenceRequest> SwapPreferences { get; init; } = [];
}

/// <summary>Updates listing details and its swap preferences.</summary>
public sealed record UpdateListingRequest
{
    [Required]
    public required Guid DeviceModelId { get; init; }

    public required ListingIntent Intent { get; init; }

    public required DeviceCondition Condition { get; init; }

    [MaxLength(50)]
    public string? Storage { get; init; }

    [MaxLength(80)]
    public string? Colour { get; init; }

    public required NetworkStatus NetworkStatus { get; init; }

    [Range(0, 100)]
    public int? BatteryHealthPercentage { get; init; }

    [Range(0, long.MaxValue)]
    public long? AskingPriceKobo { get; init; }

    [Required, MinLength(1), MaxLength(4000)]
    public required string Description { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public required string State { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public required string City { get; init; }

    public ConditionDisclosureRequest? ConditionDisclosure { get; init; }

    [MaxLength(20)]
    public IReadOnlyList<ListingPreferenceRequest> SwapPreferences { get; init; } = [];
}

/// <summary>Changes a listing's lifecycle status.</summary>
public sealed record ChangeListingStatusRequest
{
    public required ListingStatus Status { get; init; }
}

/// <summary>Confirms a direct Cloudinary upload before attaching it to a listing.</summary>
public sealed record AttachListingImageRequest
{
    [Required, MaxLength(255)]
    public required string PublicId { get; init; }

    [Range(1, long.MaxValue)]
    public required long Version { get; init; }

    [Required, MaxLength(128)]
    public required string Signature { get; init; }

    [Required, MaxLength(10)]
    public required string Format { get; init; }

    [Range(1, 10485760)]
    public required long Bytes { get; init; }
}

/// <summary>A page of listings with pagination metadata.</summary>
public sealed record ListingPageResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>A listing visible to its owner or in public discovery.</summary>
public sealed record ListingResponse(
    Guid Id,
    Guid OwnerId,
    Guid DeviceModelId,
    string BrandName,
    string ModelName,
    ListingIntent Intent,
    DeviceCondition Condition,
    string? Storage,
    string? Colour,
    NetworkStatus NetworkStatus,
    int? BatteryHealthPercentage,
    long? AskingPriceKobo,
    string Description,
    string State,
    string City,
    ListingStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt,
    IReadOnlyList<ListingImageResponse> Images,
    IReadOnlyList<ListingPreferenceResponse> SwapPreferences,
    ListingConditionDisclosure ConditionDisclosure);

/// <summary>Structured fault, repair-history, and included-accessory disclosure for a listed phone.</summary>
public sealed record ConditionDisclosureRequest
{
    public FaultDisclosureStatus FaultStatus { get; init; } = FaultDisclosureStatus.NotFullyChecked;

    public IReadOnlyList<ListingFault> Faults { get; init; } = [];

    public RepairHistoryStatus RepairHistoryStatus { get; init; } = RepairHistoryStatus.Unknown;

    public IReadOnlyList<ListingRepair> Repairs { get; init; } = [];

    public IReadOnlyList<IncludedAccessory> IncludedAccessories { get; init; } = [];

    [MaxLength(500)]
    public string? OtherAccessoryNotes { get; init; }

    public ListingConditionDisclosure ToDomain() =>
        new(
            FaultStatus,
            Faults ?? [],
            RepairHistoryStatus,
            Repairs ?? [],
            IncludedAccessories ?? [],
            OtherAccessoryNotes);
}

/// <summary>An image attached to a listing.</summary>
public sealed record ListingImageResponse(Guid Id, string ImageUrl, int DisplayOrder);

/// <summary>A desired device and swap terms for a listing.</summary>
public sealed record ListingPreferenceResponse(
    Guid Id,
    Guid? DesiredBrandId,
    Guid? DesiredModelId,
    string? StoragePreference,
    DeviceCondition? MinimumCondition,
    long? MaximumAmountOwnerWillAddKobo,
    long? AmountOwnerExpectsToReceiveKobo,
    string? Notes);

/// <summary>A compatible public listing and its swap compatibility classification.</summary>
public sealed record SwapMatchResponse(
    Guid ListingId,
    Guid DeviceModelId,
    string BrandName,
    string ModelName,
    ListingIntent Intent,
    DeviceCondition Condition,
    string? Storage,
    string State,
    string City,
    long? AskingPriceKobo,
    SwapMatchCategory Category,
    int CompatibilityScore);

/// <summary>Fields used by a client to upload an image directly to Cloudinary.</summary>
public sealed record ListingImageUploadSignatureResponse(
    string CloudName,
    string ApiKey,
    string UploadUrl,
    long Timestamp,
    string PublicId,
    string Signature,
    string UploadPreset,
    IReadOnlyList<string> AllowedFormats,
    long MaximumBytes);
