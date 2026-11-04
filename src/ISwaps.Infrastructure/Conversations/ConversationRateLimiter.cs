using System.Threading.RateLimiting;

namespace ISwaps.Infrastructure.Conversations;

public enum ConversationRateLimit
{
    Initiation,
    Message,
    Report
}

public sealed class ConversationRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _initiations = CreateLimiter(5, TimeSpan.FromMinutes(15));
    private readonly PartitionedRateLimiter<Guid> _messages = CreateLimiter(30, TimeSpan.FromMinutes(1));
    private readonly PartitionedRateLimiter<Guid> _reports = CreateLimiter(3, TimeSpan.FromHours(1));

    public bool TryAcquire(Guid userId, ConversationRateLimit operation)
    {
        using var lease = GetLimiter(operation).AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose()
    {
        _initiations.Dispose();
        _messages.Dispose();
        _reports.Dispose();
    }

    private PartitionedRateLimiter<Guid> GetLimiter(ConversationRateLimit operation) =>
        operation switch
        {
            ConversationRateLimit.Initiation => _initiations,
            ConversationRateLimit.Message => _messages,
            ConversationRateLimit.Report => _reports,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

    private static PartitionedRateLimiter<Guid> CreateLimiter(int permitLimit, TimeSpan window) =>
        PartitionedRateLimiter.Create<Guid, Guid>(userId =>
            RateLimitPartition.GetFixedWindowLimiter(
                userId,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = window,
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
}
