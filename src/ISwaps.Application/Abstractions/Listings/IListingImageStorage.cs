namespace ISwaps.Application.Abstractions.Listings;

public interface IListingImageStorage
{
    bool IsConfigured { get; }

    ImageUploadSignature CreateUploadSignature(string publicId);

    Task<UploadedListingImage> VerifyUploadedImageAsync(
        string publicId,
        long version,
        string uploadSignature,
        string format,
        long bytes,
        CancellationToken cancellationToken);

    Task DeleteAsync(string publicId, CancellationToken cancellationToken);
}
