using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class AdminAuditLog : Entity
{
    private AdminAuditLog()
    {
    }

    public AdminAuditLog(
        Guid actorUserId,
        string action,
        string targetType,
        Guid targetId,
        string reason)
    {
        if (actorUserId == Guid.Empty || targetId == Guid.Empty)
        {
            throw new ArgumentException("An audit entry requires an administrator and target.");
        }

        ActorUserId = actorUserId;
        Action = Required(action, nameof(action), 100);
        TargetType = Required(targetType, nameof(targetType), 80);
        TargetId = targetId;
        Reason = Required(reason, nameof(reason), 500);
    }

    public Guid ActorUserId { get; private set; }
    public string Action { get; private set; } = null!;
    public string TargetType { get; private set; } = null!;
    public Guid TargetId { get; private set; }
    public string Reason { get; private set; } = null!;

    private static string Required(string value, string name, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maximumLength)
        {
            throw new ArgumentException($"A value of 1-{maximumLength} characters is required.", name);
        }

        return value.Trim();
    }
}
