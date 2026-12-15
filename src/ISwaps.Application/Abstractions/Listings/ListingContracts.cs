using ISwaps.Domain.Enums;
using ISwaps.Domain.Entities;

namespace ISwaps.Application.Abstractions.Listings;

public enum ListingOperationStatus
{
    Succeeded,
    InvalidInput,
    NotFound,
    Forbidden,
    Conflict,
    StorageUnavailable
}

public sealed record ListingError(string Code, string Description);

public sealed record ListingResult<T>(
    ListingOperationStatus Status,
    T? Value = default,
    IReadOnlyList<ListingError>? Errors = null)
{
    public static ListingResult<T> Success(T value) =>
        new(ListingOperationStatus.Succeeded, value);

    public static ListingResult<T> Failure(
        ListingOperationStatus status,
        IReadOnlyList<ListingError>? errors = null) =>
        new(status, Errors: errors);
}

public sealed record ListingPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public enum ListingSortOrder
{
    Newest,
    PriceAscending,
    PriceDescending
}

public sealed record ListingPreferenceInput(
    Guid? DesiredBrandId,
    Guid? DesiredModelId,
    string? StoragePreference,
    DeviceCondition? MinimumCondition,
    long? MaximumAmountOwnerWillAddKobo,
    long? AmountOwnerExpectsToReceiveKobo,
    string? Notes);

public sealed record ListingImageItem(Guid Id, string ImageUrl, int DisplayOrder);

public sealed record ListingPreferenceItem(
    Guid Id,
    Guid? DesiredBrandId,
    Guid? DesiredModelId,
    string? StoragePreference,
    DeviceCondition? MinimumCondition,
    long? MaximumAmountOwnerWillAddKobo,
    long? AmountOwnerExpectsToReceiveKobo,
    string? Notes);

public sealed record ListingItem(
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
    IReadOnlyList<ListingImageItem> Images,
    IReadOnlyList<ListingPreferenceItem> SwapPreferences,
    ListingConditionDisclosure ConditionDisclosure);

public sealed record UploadedListingImage(string PublicId, string Url);

public sealed record ImageUploadSignature(
    string CloudName,
    string ApiKey,
    string UploadUrl,
    long Timestamp,
    string PublicId,
    string Signature,
    string UploadPreset,
    string[] AllowedFormats,
    long MaximumBytes);
