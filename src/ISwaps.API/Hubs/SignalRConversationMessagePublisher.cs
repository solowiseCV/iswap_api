using ISwaps.Application.Abstractions.Conversations;
using Microsoft.AspNetCore.SignalR;

namespace ISwaps.API.Hubs;

public sealed class SignalRConversationMessagePublisher(
    IHubContext<ChatHub> hubContext) : IConversationMessagePublisher
{
    public Task PublishAsync(
        ConversationMessageItem message,
        CancellationToken cancellationToken) =>
        hubContext.Clients
            .Group(ChatHub.ConversationGroup(message.ConversationId))
            .SendAsync("ReceiveMessage", message, cancellationToken);
}
