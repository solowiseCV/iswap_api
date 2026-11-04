namespace ISwaps.Application.Abstractions.Listings;

public interface ISwapMatchingService
{
    Task<ListingResult<ListingPage<SwapMatchItem>>> GetMatchesAsync(
        Guid ownerId,
        Guid? listingId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
}
