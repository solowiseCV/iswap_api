using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class ListingImage : Entity
{
    private ListingImage()
    {
    }

    public ListingImage(Guid listingId, string publicId, string imageUrl, int displayOrder)
    {
        if (listingId == Guid.Empty)
        {
            throw new ArgumentException("An image must belong to a listing.", nameof(listingId));
        }

        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || imageUrl.Length > 2048)
        {
            throw new ArgumentException("A valid HTTP(S) image URL is required.", nameof(imageUrl));
        }

        if (displayOrder < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(displayOrder));
        }

        if (string.IsNullOrWhiteSpace(publicId) || publicId.Length > 255)
        {
            throw new ArgumentException("A Cloudinary public ID of at most 255 characters is required.", nameof(publicId));
        }

        ListingId = listingId;
        PublicId = publicId;
        ImageUrl = imageUrl;
        DisplayOrder = displayOrder;
    }

    public Guid ListingId { get; private set; }
    public string? PublicId { get; private set; }
    public string ImageUrl { get; private set; } = null!;
    public int DisplayOrder { get; private set; }

    public void ChangeDisplayOrder(int displayOrder)
    {
        if (displayOrder < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(displayOrder));
        }

        DisplayOrder = displayOrder;
        MarkUpdated();
    }
}
