namespace ISwaps.Application.Abstractions.Conversations;

public enum ConversationOperationStatus
{
    Succeeded,
    InvalidInput,
    NotFound,
    Forbidden,
    Conflict,
    RateLimited
}

public sealed record ConversationError(string Code, string Description);

public sealed record ConversationResult<T>(
    ConversationOperationStatus Status,
    T? Value = default,
    IReadOnlyList<ConversationError>? Errors = null,
    bool ResourceCreated = false)
{
    public static ConversationResult<T> Success(T value, bool resourceCreated = false) =>
        new(ConversationOperationStatus.Succeeded, value, ResourceCreated: resourceCreated);

    public static ConversationResult<T> Failure(
        ConversationOperationStatus status,
        string code,
        string description) =>
        new(status, Errors: [new ConversationError(code, description)]);
}

public sealed record ConversationPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ConversationItem(
    Guid Id,
    Guid ListingId,
    Guid OtherParticipantId,
    string OtherParticipantName,
    string BrandName,
    string ModelName,
    DateTimeOffset CreatedAt,
    int UnreadCount);

public sealed record ConversationMessageItem(
    Guid Id,
    Guid ConversationId,
    Guid SenderUserId,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record ConversationMessagePage(
    IReadOnlyList<ConversationMessageItem> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ConversationReadReceipt(int MessagesMarkedRead);
