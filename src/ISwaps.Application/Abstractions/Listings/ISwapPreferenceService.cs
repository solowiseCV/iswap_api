namespace ISwaps.Application.Abstractions.Listings;

public interface ISwapPreferenceService
{
    Task<ListingResult<ListingPreferenceItem>> AddAsync(
        Guid ownerId,
        Guid listingId,
        ListingPreferenceInput preference,
        CancellationToken cancellationToken);

    Task<ListingResult<ListingPreferenceItem>> UpdateAsync(
        Guid ownerId,
        Guid preferenceId,
        ListingPreferenceInput preference,
        CancellationToken cancellationToken);

    Task<ListingResult<bool>> DeleteAsync(
        Guid ownerId,
        Guid preferenceId,
        CancellationToken cancellationToken);
}
