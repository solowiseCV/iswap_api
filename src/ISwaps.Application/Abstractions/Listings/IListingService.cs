using ISwaps.Domain.Enums;
using ISwaps.Domain.Entities;

namespace ISwaps.Application.Abstractions.Listings;

public interface IListingService
{
    Task<ListingResult<ListingItem>> CreateAsync(
        Guid ownerId,
        Guid deviceModelId,
        ListingIntent intent,
        DeviceCondition condition,
        string? storage,
        string? colour,
        NetworkStatus networkStatus,
        int? batteryHealthPercentage,
        long? askingPriceKobo,
        string description,
        string state,
        string city,
        ListingConditionDisclosure? conditionDisclosure,
        IReadOnlyList<ListingPreferenceInput> swapPreferences,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingItem>> GetAsync(
        Guid listingId,
        Guid? viewerId,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingPage<ListingItem>>> GetPublicListingsAsync(
        string? search,
        string? state,
        string? city,
        Guid? brandId,
        Guid? modelId,
        ListingIntent? intent,
        DeviceCondition? condition,
        string? storage,
        long? minimumPriceKobo,
        long? maximumPriceKobo,
        bool? swapAvailable,
        ListingSortOrder sortOrder,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ListingResult<bool>> SaveAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken);

    Task<ListingResult<bool>> UnsaveAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingPage<ListingItem>>> GetSavedListingsAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingPage<ListingItem>>> GetUserListingsAsync(
        Guid ownerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingItem>> UpdateAsync(
        Guid ownerId,
        Guid listingId,
        Guid deviceModelId,
        ListingIntent intent,
        DeviceCondition condition,
        string? storage,
        string? colour,
        NetworkStatus networkStatus,
        int? batteryHealthPercentage,
        long? askingPriceKobo,
        string description,
        string state,
        string city,
        ListingConditionDisclosure? conditionDisclosure,
        IReadOnlyList<ListingPreferenceInput> swapPreferences,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingItem>> ChangeStatusAsync(
        Guid ownerId,
        Guid listingId,
        ListingStatus status,
        CancellationToken cancellationToken);

    Task<ListingResult<bool>> SuspendAsync(
        Guid listingId,
        CancellationToken cancellationToken);

    Task<ListingResult<ImageUploadSignature>> CreateImageUploadSignatureAsync(
        Guid ownerId,
        Guid listingId,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingImageItem>> AttachImageAsync(
        Guid ownerId,
        Guid listingId,
        string publicId,
        long version,
        string uploadSignature,
        string format,
        long bytes,
        CancellationToken cancellationToken);

    Task<ListingResult<bool>> DeleteImageAsync(
        Guid ownerId,
        Guid listingId,
        Guid imageId,
        CancellationToken cancellationToken);

    Task<ListingResult<bool>> RemoveAsync(
        Guid ownerId,
        Guid listingId,
        CancellationToken cancellationToken);
}
