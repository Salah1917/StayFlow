using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using StayFlow.Modules.Messaging.Contracts;
using StayFlow.SharedKernel.Observability;

namespace StayFlow.Modules.Messaging.Hubs;

[Authorize]
public sealed class ChatHub(
    IMessagingApi messaging,
    ISignalRMetrics metrics) : Hub
{
    public static string UserGroup(Guid userId) => $"user:{userId:D}";

    public override async Task OnConnectedAsync()
    {
        metrics.ConnectionOpened();
        if (TryGetUserId(out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        metrics.ConnectionClosed();
        await base.OnDisconnectedAsync(exception);
    }

    public async Task<ChatMessageResponse> SendMessage(
        Guid conversationId,
        string text,
        string clientMessageId)
    {
        var senderId = RequireUserId();
        var result = await messaging.SendMessageAsync(conversationId, senderId, text, clientMessageId, Context.ConnectionAborted);
        if (!result.IsSuccess)
        {
            throw new HubException($"{result.Error!.Code}: {result.Error.Description}");
        }

        return result.Value;
    }

    public async Task MarkRead(Guid conversationId, Guid lastMessageId)
    {
        var readerId = RequireUserId();
        var result = await messaging.MarkReadAsync(conversationId, readerId, lastMessageId, Context.ConnectionAborted);
        if (!result.IsSuccess)
        {
            throw new HubException($"{result.Error!.Code}: {result.Error.Description}");
        }
    }

    public async Task Typing(Guid conversationId)
    {
        var userId = RequireUserId();
        var convs = await messaging.GetConversationsAsync(userId, Context.ConnectionAborted);
        var conv = convs.Value.FirstOrDefault(c => c.Id == conversationId);
        if (conv is null)
        {
            throw new HubException("forbidden: Not a participant of this conversation.");
        }

        var otherId = conv.GuestId == userId ? conv.HostId : conv.GuestId;
        await Clients.Group(UserGroup(otherId)).SendAsync("Typing", new
        {
            conversation_id = conversationId,
            user_id = userId
        }, Context.ConnectionAborted);
    }

    private Guid RequireUserId() =>
        TryGetUserId(out var id) ? id : throw new HubException("unauthorized: Missing user identity.");

    private bool TryGetUserId(out Guid userId)
    {
        var raw = Context.User?.FindFirstValue("user_id")
            ?? Context.User?.FindFirstValue("sub")
            ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out userId);
    }
}
