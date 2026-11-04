using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class MessageAttachment : Entity
{
    private MessageAttachment()
    {
    }

    public MessageAttachment(Guid messageId, string fileUrl, string contentType, long sizeBytes)
    {
        if (messageId == Guid.Empty)
        {
            throw new ArgumentException("An attachment must belong to a message.", nameof(messageId));
        }

        if (!Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || fileUrl.Length > 2048)
        {
            throw new ArgumentException("A valid HTTP(S) file URL is required.", nameof(fileUrl));
        }

        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > 120 || sizeBytes <= 0)
        {
            throw new ArgumentException("A valid content type and positive file size are required.");
        }

        MessageId = messageId;
        FileUrl = fileUrl;
        ContentType = contentType.Trim();
        SizeBytes = sizeBytes;
    }

    public Guid MessageId { get; private set; }
    public string FileUrl { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public long SizeBytes { get; private set; }
}
