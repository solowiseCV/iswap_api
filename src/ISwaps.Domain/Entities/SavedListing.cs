using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class SavedListing : Entity
{
    private SavedListing()
    {
    }

    public SavedListing(Guid userId, Guid listingId)
    {
        if (userId == Guid.Empty || listingId == Guid.Empty)
        {
            throw new ArgumentException("A saved listing requires a user and listing.");
        }

        UserId = userId;
        ListingId = listingId;
    }

    public Guid UserId { get; private set; }
    public Guid ListingId { get; private set; }
}
