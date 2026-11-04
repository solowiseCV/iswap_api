using System.Security.Claims;
using ISwaps.Application.Abstractions.Conversations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ISwaps.API.Hubs;

[Authorize]
public sealed class ChatHub(
    IConversationService conversationService,
    IConversationMessagePublisher messagePublisher) : Hub
{
    public static string ConversationGroup(Guid conversationId) =>
        $"conversation:{conversationId:N}";

    public async Task JoinConversation(Guid conversationId)
    {
        var userId = GetUserId();
        if (!await conversationService.CanJoinRealtimeAsync(
                userId, conversationId, Context.ConnectionAborted))
        {
            throw new HubException("The conversation is unavailable.");
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId, ConversationGroup(conversationId), Context.ConnectionAborted);
    }

    public Task LeaveConversation(Guid conversationId) =>
        Groups.RemoveFromGroupAsync(
            Context.ConnectionId, ConversationGroup(conversationId), Context.ConnectionAborted);

    public async Task<ConversationMessageItem> SendMessage(Guid conversationId, string body)
    {
        var result = await conversationService.SendMessageAsync(
            GetUserId(), conversationId, body, Context.ConnectionAborted);
        if (result.Status != ConversationOperationStatus.Succeeded)
        {
            throw new HubException(
                result.Errors?.FirstOrDefault()?.Description ?? "The message could not be sent.");
        }

        await messagePublisher.PublishAsync(result.Value!, Context.ConnectionAborted);
        return result.Value!;
    }

    private Guid GetUserId()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(userId, out var parsed)
            ? parsed
            : throw new HubException("The authenticated user is unavailable.");
    }
}
