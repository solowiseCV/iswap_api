namespace ISwaps.Application.Abstractions.Conversations;

public interface IConversationService
{
    Task<ConversationResult<ConversationItem>> CreateAsync(
        Guid initiatorUserId,
        Guid listingId,
        Guid recipientUserId,
        CancellationToken cancellationToken);

    Task<ConversationResult<ConversationPage<ConversationItem>>> GetAllAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ConversationResult<ConversationItem>> GetAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken);

    Task<ConversationResult<ConversationMessagePage>> GetMessagesAsync(
        Guid userId,
        Guid conversationId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ConversationResult<ConversationMessageItem>> SendMessageAsync(
        Guid userId,
        Guid conversationId,
        string body,
        CancellationToken cancellationToken);

    Task<ConversationResult<ConversationReadReceipt>> MarkReadAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken);

    Task<ConversationResult<Guid>> ReportAsync(
        Guid userId,
        Guid conversationId,
        string reason,
        string? explanation,
        CancellationToken cancellationToken);

    Task<ConversationResult<bool>> BlockAsync(
        Guid blockerUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken);

    Task<ConversationResult<bool>> UnblockAsync(
        Guid blockerUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken);

    Task<bool> CanJoinRealtimeAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken);
}

public interface IConversationMessagePublisher
{
    Task PublishAsync(
        ConversationMessageItem message,
        CancellationToken cancellationToken);
}
