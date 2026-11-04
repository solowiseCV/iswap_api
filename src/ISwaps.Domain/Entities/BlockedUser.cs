using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class BlockedUser : Entity
{
    private BlockedUser()
    {
    }

    public BlockedUser(Guid blockerUserId, Guid blockedUserId)
    {
        if (blockerUserId == Guid.Empty || blockedUserId == Guid.Empty || blockerUserId == blockedUserId)
        {
            throw new ArgumentException("A user cannot block themselves; both user IDs are required.");
        }

        BlockerUserId = blockerUserId;
        BlockedUserId = blockedUserId;
    }

    public Guid BlockerUserId { get; private set; }
    public Guid BlockedUserId { get; private set; }
}
