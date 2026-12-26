using StayFlow.Modules.Messaging.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Messaging;

public interface IMessagingApi
{
    Task<Result<ConversationSummaryResponse>> StartOrContinueConversationAsync(
        Guid guestId,
        StartConversationRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ConversationSummaryResponse>>> GetConversationsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ChatMessageResponse>>> GetMessagesAsync(
        Guid conversationId,
        Guid requesterId,
        Guid? beforeMessageId,
        Guid? afterMessageId,
        int limit,
        CancellationToken cancellationToken = default);

    Task<Result<ChatMessageResponse>> SendMessageAsync(
        Guid conversationId,
        Guid senderId,
        string text,
        string? clientMessageId,
        CancellationToken cancellationToken = default);

    Task<Result<int>> MarkReadAsync(
        Guid conversationId,
        Guid readerId,
        Guid lastMessageId,
        CancellationToken cancellationToken = default);

    Task<HostResponseStatsDto> GetHostResponseStatsAsync(
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task PushNotificationAsync(
        Guid userId,
        object notificationPayload,
        CancellationToken cancellationToken = default);
}
