using ISwaps.Application.Abstractions.Conversations;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Conversations;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Conversations;

public sealed class ConversationService(
    AppDbContext dbContext,
    ConversationRateLimiter rateLimiter) : IConversationService
{
    private readonly AppDbContext _dbContext = dbContext;

    public async Task<ConversationResult<ConversationItem>> CreateAsync(
        Guid initiatorUserId,
        Guid listingId,
        Guid recipientUserId,
        CancellationToken cancellationToken)
    {
        if (initiatorUserId == Guid.Empty
            || listingId == Guid.Empty
            || recipientUserId == Guid.Empty
            || initiatorUserId == recipientUserId)
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.InvalidInput,
                "InvalidConversation",
                "A conversation requires a listing and a different recipient.");
        }

        var initiatorIsEligible = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == initiatorUserId
                && !user.IsDisabled
                && user.EmailConfirmed,
                cancellationToken);
        if (!initiatorIsEligible)
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.Forbidden,
                "AccountNotEligible",
                "A confirmed, enabled account is required to start a conversation.");
        }

        var now = DateTimeOffset.UtcNow;
        var hasActiveSubscription = await _dbContext.Subscriptions
            .AsNoTracking()
            .AnyAsync(subscription => subscription.UserId == initiatorUserId
                && (subscription.Status == SubscriptionStatus.Active
                    || subscription.Status == SubscriptionStatus.PastDue)
                && subscription.StartsAt <= now
                && subscription.EndsAt > now,
                cancellationToken);
        if (!hasActiveSubscription)
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.Forbidden,
                "ActiveSubscriptionRequired",
                "An active subscription is required to start a conversation.");
        }

        var listingIsEligible = await _dbContext.Listings
            .AsNoTracking()
            .AnyAsync(listing => listing.Id == listingId
                && listing.OwnerId == recipientUserId
                && listing.Status == ListingStatus.Active
                && listing.ExpiresAt > now,
                cancellationToken);
        var recipientIsEligible = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(user => user.Id == recipientUserId
                && !user.IsDisabled
                && user.EmailConfirmed,
                cancellationToken);
        if (!listingIsEligible || !recipientIsEligible)
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.NotFound,
                "ConversationTargetNotFound",
                "The listing owner or active listing was not found.");
        }

        if (await AreBlockedAsync(initiatorUserId, recipientUserId, cancellationToken))
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.Conflict,
                "ConversationBlocked",
                "A blocked relationship prevents starting this conversation.");
        }

        if (!rateLimiter.TryAcquire(initiatorUserId, ConversationRateLimit.Initiation))
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.RateLimited,
                "ConversationRateLimit",
                "Too many conversations were started. Try again later.");
        }

        var existing = await _dbContext.Conversations
            .AsNoTracking()
            .Where(conversation => conversation.ListingId == listingId
                && ((conversation.ParticipantOneUserId == initiatorUserId
                        && conversation.ParticipantTwoUserId == recipientUserId)
                    || (conversation.ParticipantOneUserId == recipientUserId
                        && conversation.ParticipantTwoUserId == initiatorUserId)))
            .Select(conversation => conversation.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (existing != Guid.Empty)
        {
            var existingConversation = await _dbContext.Conversations
                .AsNoTracking()
                .SingleAsync(conversation => conversation.Id == existing, cancellationToken);
            var existingItem = (await MapConversationItemsAsync(
                initiatorUserId, [existingConversation], cancellationToken))[0];
            return ConversationResult<ConversationItem>.Success(existingItem);
        }

        var entity = new Conversation(listingId, initiatorUserId, recipientUserId);
        _dbContext.Conversations.Add(entity);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            _dbContext.Entry(entity).State = EntityState.Detached;
            var duplicateId = await _dbContext.Conversations
                .AsNoTracking()
                .Where(conversation => conversation.ListingId == listingId
                    && conversation.ParticipantOneUserId == entity.ParticipantOneUserId
                    && conversation.ParticipantTwoUserId == entity.ParticipantTwoUserId)
                .Select(conversation => conversation.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (duplicateId == Guid.Empty)
            {
                throw;
            }

            var duplicateConversation = await _dbContext.Conversations
                .AsNoTracking()
                .SingleAsync(conversation => conversation.Id == duplicateId, cancellationToken);
            var duplicateItem = (await MapConversationItemsAsync(
                initiatorUserId, [duplicateConversation], cancellationToken))[0];
            return ConversationResult<ConversationItem>.Success(duplicateItem);
        }

        var item = (await MapConversationItemsAsync(
            initiatorUserId, [entity], cancellationToken))[0];
        return ConversationResult<ConversationItem>.Success(item, resourceCreated: true);
    }

    public async Task<ConversationResult<ConversationPage<ConversationItem>>> GetAllAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return Failure<ConversationPage<ConversationItem>>(
                ConversationOperationStatus.InvalidInput,
                "InvalidPagination",
                "Page must be positive and page size must be between 1 and 100.");
        }

        var query = _dbContext.Conversations.AsNoTracking()
            .Where(conversation => conversation.ParticipantOneUserId == userId
                || conversation.ParticipantTwoUserId == userId);
        var totalCount = await query.CountAsync(cancellationToken);
        var conversations = await query
            .OrderByDescending(conversation => conversation.CreatedAt)
            .ThenByDescending(conversation => conversation.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToArrayAsync(cancellationToken);
        var items = await MapConversationItemsAsync(userId, conversations, cancellationToken);
        return ConversationResult<ConversationPage<ConversationItem>>.Success(
            new ConversationPage<ConversationItem>(items, page, pageSize, totalCount));
    }

    public async Task<ConversationResult<ConversationItem>> GetAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await _dbContext.Conversations
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == conversationId
                && (candidate.ParticipantOneUserId == userId
                    || candidate.ParticipantTwoUserId == userId),
                cancellationToken);
        if (conversation is null)
        {
            return Failure<ConversationItem>(
                ConversationOperationStatus.NotFound,
                "ConversationNotFound",
                "The conversation was not found.");
        }

        var item = (await MapConversationItemsAsync(userId, [conversation], cancellationToken))[0];
        return ConversationResult<ConversationItem>.Success(item);
    }

    public async Task<ConversationResult<ConversationMessagePage>> GetMessagesAsync(
        Guid userId,
        Guid conversationId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return Failure<ConversationMessagePage>(
                ConversationOperationStatus.InvalidInput,
                "InvalidPagination",
                "Page must be positive and page size must be between 1 and 100.");
        }

        if (!await IsParticipantAsync(userId, conversationId, cancellationToken))
        {
            return Failure<ConversationMessagePage>(
                ConversationOperationStatus.NotFound,
                "ConversationNotFound",
                "The conversation was not found.");
        }

        var query = _dbContext.Messages.AsNoTracking()
            .Where(message => message.ConversationId == conversationId);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(message => message.CreatedAt)
            .ThenBy(message => message.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(message => new ConversationMessageItem(
                message.Id,
                message.ConversationId,
                message.SenderUserId,
                message.Body,
                message.CreatedAt,
                message.ReadAt))
            .ToArrayAsync(cancellationToken);
        return ConversationResult<ConversationMessagePage>.Success(
            new ConversationMessagePage(items, page, pageSize, totalCount));
    }

    public async Task<ConversationResult<ConversationMessageItem>> SendMessageAsync(
        Guid userId,
        Guid conversationId,
        string body,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(body) || body.Trim().Length > 5000)
        {
            return Failure<ConversationMessageItem>(
                ConversationOperationStatus.InvalidInput,
                "InvalidMessage",
                "Message body must contain 1-5000 characters.");
        }

        var conversation = await _dbContext.Conversations
            .SingleOrDefaultAsync(candidate => candidate.Id == conversationId
                && (candidate.ParticipantOneUserId == userId
                    || candidate.ParticipantTwoUserId == userId),
                cancellationToken);
        if (conversation is null)
        {
            return Failure<ConversationMessageItem>(
                ConversationOperationStatus.NotFound,
                "ConversationNotFound",
                "The conversation was not found.");
        }

        var otherParticipantId = conversation.ParticipantOneUserId == userId
            ? conversation.ParticipantTwoUserId
            : conversation.ParticipantOneUserId;
        if (await AreBlockedAsync(userId, otherParticipantId, cancellationToken))
        {
            return Failure<ConversationMessageItem>(
                ConversationOperationStatus.Conflict,
                "ConversationBlocked",
                "Messages cannot be sent while a participant has blocked the other.");
        }

        if (!rateLimiter.TryAcquire(userId, ConversationRateLimit.Message))
        {
            return Failure<ConversationMessageItem>(
                ConversationOperationStatus.RateLimited,
                "MessageRateLimit",
                "Too many messages were sent. Try again later.");
        }

        var message = new Message(conversationId, userId, body);
        _dbContext.Messages.Add(message);
        _dbContext.Notifications.Add(new Notification(
            otherParticipantId,
            NotificationType.NewMessage,
            "New message",
            "You received a new message.",
            $"/api/v1/conversations/{conversationId}",
            $"message:{message.Id}"));
        await _dbContext.SaveChangesAsync(cancellationToken);
        return ConversationResult<ConversationMessageItem>.Success(ToMessageItem(message));
    }

    public async Task<ConversationResult<ConversationReadReceipt>> MarkReadAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        if (!await IsParticipantAsync(userId, conversationId, cancellationToken))
        {
            return Failure<ConversationReadReceipt>(
                ConversationOperationStatus.NotFound,
                "ConversationNotFound",
                "The conversation was not found.");
        }

        var now = DateTimeOffset.UtcNow;
        var marked = await _dbContext.Messages
            .Where(message => message.ConversationId == conversationId
                && message.SenderUserId != userId
                && message.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.ReadAt, now), cancellationToken);
        return ConversationResult<ConversationReadReceipt>.Success(
            new ConversationReadReceipt(marked));
    }

    public async Task<ConversationResult<Guid>> ReportAsync(
        Guid userId,
        Guid conversationId,
        string reason,
        string? explanation,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 100
            || explanation?.Trim().Length > 2000)
        {
            return Failure<Guid>(
                ConversationOperationStatus.InvalidInput,
                "InvalidReport",
                "A report reason of at most 100 characters and an explanation of at most 2000 characters are required.");
        }

        if (!await IsParticipantAsync(userId, conversationId, cancellationToken))
        {
            return Failure<Guid>(
                ConversationOperationStatus.NotFound,
                "ConversationNotFound",
                "The conversation was not found.");
        }

        if (!rateLimiter.TryAcquire(userId, ConversationRateLimit.Report))
        {
            return Failure<Guid>(
                ConversationOperationStatus.RateLimited,
                "ReportRateLimit",
                "Too many reports were submitted. Try again later.");
        }

        var conversation = await _dbContext.Conversations
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == conversationId, cancellationToken);
        var otherParticipantId = conversation.ParticipantOneUserId == userId
            ? conversation.ParticipantTwoUserId
            : conversation.ParticipantOneUserId;
        var report = new Report(
            userId,
            otherParticipantId,
            null,
            null,
            conversationId,
            reason,
            explanation);
        _dbContext.Reports.Add(report);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return ConversationResult<Guid>.Success(report.Id, resourceCreated: true);
    }

    public async Task<ConversationResult<bool>> BlockAsync(
        Guid blockerUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken)
    {
        if (blockerUserId == Guid.Empty || blockedUserId == Guid.Empty || blockerUserId == blockedUserId)
        {
            return Failure<bool>(
                ConversationOperationStatus.InvalidInput,
                "InvalidBlock",
                "A user cannot block themselves.");
        }

        if (!await _dbContext.Users.AsNoTracking()
                .AnyAsync(user => user.Id == blockedUserId, cancellationToken))
        {
            return Failure<bool>(
                ConversationOperationStatus.NotFound,
                "BlockTargetNotFound",
                "The user to block was not found.");
        }

        if (await _dbContext.BlockedUsers.AnyAsync(
                block => block.BlockerUserId == blockerUserId && block.BlockedUserId == blockedUserId,
                cancellationToken))
        {
            return ConversationResult<bool>.Success(true);
        }

        _dbContext.BlockedUsers.Add(new BlockedUser(blockerUserId, blockedUserId));
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var trackedBlock = _dbContext.ChangeTracker.Entries<BlockedUser>()
                .SingleOrDefault(entry => entry.Entity.BlockerUserId == blockerUserId
                    && entry.Entity.BlockedUserId == blockedUserId);
            if (trackedBlock is not null)
            {
                trackedBlock.State = EntityState.Detached;
            }

            if (!await _dbContext.BlockedUsers.AsNoTracking().AnyAsync(
                    block => block.BlockerUserId == blockerUserId && block.BlockedUserId == blockedUserId,
                    cancellationToken))
            {
                throw;
            }
        }

        return ConversationResult<bool>.Success(true);
    }

    public async Task<ConversationResult<bool>> UnblockAsync(
        Guid blockerUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken)
    {
        var block = await _dbContext.BlockedUsers.SingleOrDefaultAsync(
            candidate => candidate.BlockerUserId == blockerUserId
                && candidate.BlockedUserId == blockedUserId,
            cancellationToken);
        if (block is not null)
        {
            _dbContext.BlockedUsers.Remove(block);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return ConversationResult<bool>.Success(true);
    }

    public async Task<bool> CanJoinRealtimeAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var participants = await _dbContext.Conversations
            .AsNoTracking()
            .Where(conversation => conversation.Id == conversationId
                && (conversation.ParticipantOneUserId == userId
                    || conversation.ParticipantTwoUserId == userId))
            .Select(conversation => new
            {
                conversation.ParticipantOneUserId,
                conversation.ParticipantTwoUserId
            })
            .SingleOrDefaultAsync(cancellationToken);
        return participants is not null
            && !await AreBlockedAsync(
                participants.ParticipantOneUserId,
                participants.ParticipantTwoUserId,
                cancellationToken);
    }

    private async Task<IReadOnlyList<ConversationItem>> MapConversationItemsAsync(
        Guid userId,
        IReadOnlyList<Conversation> conversations,
        CancellationToken cancellationToken)
    {
        if (conversations.Count == 0)
        {
            return [];
        }

        var conversationIds = conversations.Select(conversation => conversation.Id).ToArray();
        var listingIds = conversations.Select(conversation => conversation.ListingId).Distinct().ToArray();
        var listingDetails = await (
                from listing in _dbContext.Listings.AsNoTracking()
                join model in _dbContext.DeviceModels.AsNoTracking()
                    on listing.DeviceModelId equals model.Id
                join brand in _dbContext.DeviceBrands.AsNoTracking()
                    on model.BrandId equals brand.Id
                where listingIds.Contains(listing.Id)
                select new
                {
                    ListingId = listing.Id,
                    BrandName = brand.Name,
                    ModelName = model.Name
                })
            .ToDictionaryAsync(item => item.ListingId, cancellationToken);

        var otherUserIds = conversations
            .Select(conversation => conversation.ParticipantOneUserId == userId
                ? conversation.ParticipantTwoUserId
                : conversation.ParticipantOneUserId)
            .Distinct()
            .ToArray();
        var participantNames = await _dbContext.UserProfiles.AsNoTracking()
            .Where(profile => otherUserIds.Contains(profile.Id))
            .ToDictionaryAsync(profile => profile.Id, profile => profile.DisplayName, cancellationToken);
        var unreadCounts = await _dbContext.Messages.AsNoTracking()
            .Where(message => conversationIds.Contains(message.ConversationId)
                && message.SenderUserId != userId
                && message.ReadAt == null)
            .GroupBy(message => message.ConversationId)
            .Select(group => new { ConversationId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.ConversationId, item => item.Count, cancellationToken);

        return conversations.Select(conversation =>
        {
            var otherUserId = conversation.ParticipantOneUserId == userId
                ? conversation.ParticipantTwoUserId
                : conversation.ParticipantOneUserId;
            var listing = listingDetails[conversation.ListingId];
            return new ConversationItem(
                conversation.Id,
                conversation.ListingId,
                otherUserId,
                participantNames.GetValueOrDefault(otherUserId, "iSwaps user"),
                listing.BrandName,
                listing.ModelName,
                conversation.CreatedAt,
                unreadCounts.GetValueOrDefault(conversation.Id));
        }).ToArray();
    }

    private Task<bool> IsParticipantAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken) =>
        _dbContext.Conversations.AsNoTracking().AnyAsync(
            conversation => conversation.Id == conversationId
                && (conversation.ParticipantOneUserId == userId
                    || conversation.ParticipantTwoUserId == userId),
            cancellationToken);

    private Task<bool> AreBlockedAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken) =>
        _dbContext.BlockedUsers.AsNoTracking().AnyAsync(
            block => (block.BlockerUserId == firstUserId && block.BlockedUserId == secondUserId)
                || (block.BlockerUserId == secondUserId && block.BlockedUserId == firstUserId),
            cancellationToken);

    private static bool IsValidPage(int page, int pageSize) =>
        page > 0
        && pageSize is >= 1 and <= 100
        && page <= int.MaxValue / pageSize;

    private static ConversationMessageItem ToMessageItem(Message message) =>
        new(message.Id, message.ConversationId, message.SenderUserId, message.Body, message.CreatedAt, message.ReadAt);

    private static ConversationResult<T> Failure<T>(
        ConversationOperationStatus status,
        string code,
        string description) =>
        ConversationResult<T>.Failure(status, code, description);
}
