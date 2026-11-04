using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class Message : Entity
{
    private Message()
    {
    }

    public Message(Guid conversationId, Guid senderUserId, string body)
    {
        if (conversationId == Guid.Empty || senderUserId == Guid.Empty)
        {
            throw new ArgumentException("A message requires a conversation and sender.");
        }

        if (string.IsNullOrWhiteSpace(body) || body.Trim().Length > 5000)
        {
            throw new ArgumentException("Message body must contain 1-5000 characters.", nameof(body));
        }

        ConversationId = conversationId;
        SenderUserId = senderUserId;
        Body = body.Trim();
    }

    public Guid ConversationId { get; private set; }
    public Guid SenderUserId { get; private set; }
    public string Body { get; private set; } = null!;
    public DateTimeOffset? ReadAt { get; private set; }
    public ICollection<MessageAttachment> Attachments { get; private set; } = new List<MessageAttachment>();
}
