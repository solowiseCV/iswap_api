namespace ISwaps.Application.Abstractions.Listings;

public sealed class ImageStorageUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class InvalidUploadedImageException(string message)
    : Exception(message);
