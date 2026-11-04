using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class Conversation : Entity
{
    private Conversation()
    {
    }

    public Conversation(Guid listingId, Guid firstUserId, Guid secondUserId)
    {
        if (listingId == Guid.Empty || firstUserId == Guid.Empty || secondUserId == Guid.Empty)
        {
            throw new ArgumentException("A conversation requires a listing and two users.");
        }

        if (firstUserId == secondUserId)
        {
            throw new ArgumentException("A user cannot start a conversation with themselves.");
        }

        ListingId = listingId;
        ParticipantOneUserId = firstUserId.CompareTo(secondUserId) < 0 ? firstUserId : secondUserId;
        ParticipantTwoUserId = firstUserId.CompareTo(secondUserId) < 0 ? secondUserId : firstUserId;
    }

    public Guid ListingId { get; private set; }
    public Guid ParticipantOneUserId { get; private set; }
    public Guid ParticipantTwoUserId { get; private set; }
    public ICollection<Message> Messages { get; private set; } = new List<Message>();
}
