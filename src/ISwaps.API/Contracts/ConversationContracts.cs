using System.ComponentModel.DataAnnotations;

namespace ISwaps.API.Contracts;

/// <summary>Starts a conversation with the owner of the selected listing.</summary>
public sealed record CreateConversationRequest
{
    [Required]
    public required Guid ListingId { get; init; }

    [Required]
    public required Guid RecipientUserId { get; init; }
}

/// <summary>Creates a text-only conversation message.</summary>
public sealed record SendConversationMessageRequest
{
    [Required, MinLength(1), MaxLength(5000)]
    public required string Body { get; init; }
}

/// <summary>Reports a conversation and its other participant for moderation review.</summary>
public sealed record ReportConversationRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public required string Reason { get; init; }

    [MaxLength(2000)]
    public string? Explanation { get; init; }
}

/// <summary>Conversation details visible to one of its participants.</summary>
public sealed record ConversationResponse(
    Guid Id,
    Guid ListingId,
    Guid OtherParticipantId,
    string OtherParticipantName,
    string BrandName,
    string ModelName,
    DateTimeOffset CreatedAt,
    int UnreadCount);

/// <summary>A persisted text message and its read status.</summary>
public sealed record ConversationMessageResponse(
    Guid Id,
    Guid ConversationId,
    Guid SenderUserId,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

/// <summary>A paginated collection of conversation or message results.</summary>
public sealed record ConversationPageResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>Describes how many incoming messages were marked as read.</summary>
public sealed record ConversationReadReceiptResponse(int MessagesMarkedRead);
