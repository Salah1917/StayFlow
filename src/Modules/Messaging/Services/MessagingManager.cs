using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Messaging.Contracts;
using StayFlow.Modules.Messaging.Data;
using StayFlow.Modules.Messaging.Domain;
using StayFlow.Modules.Messaging.Hubs;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Messaging.Services;

public sealed class MessagingManager(
    MessagingDbContext db,
    IListingLookupProvider listingLookup,
    IMessagingBookingSeam bookingSeam,
    IMessagingRateLimiter rateLimiter,
    IHubContext<ChatHub> hubContext,
    IPublisher publisher,
    IClock clock,
    ILogger<MessagingManager> logger) : IMessagingApi
{
    public async Task<Result<ConversationSummaryResponse>> StartOrContinueConversationAsync(
        Guid guestId,
        StartConversationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.ListingId == Guid.Empty)
        {
            return Fail<ConversationSummaryResponse>("listing_id_required", "listing_id is required.", ErrorType.Validation);
        }

        var listing = await listingLookup.GetByIdAsync(request.ListingId, cancellationToken);
        if (listing is null)
        {
            return Fail<ConversationSummaryResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId == guestId)
        {
            return Fail<ConversationSummaryResponse>("cannot_message_own_listing", "You cannot message your own listing.", ErrorType.Validation);
        }

        var conversation = await db.Conversations.FirstOrDefaultAsync(
            c => c.GuestId == guestId && c.HostId == listing.HostId && c.ListingId == listing.Id,
            cancellationToken);

        var now = clock.UtcNow;
        if (conversation is null)
        {
            conversation = Conversation.Create(listing.Id, guestId, listing.HostId, now);
            await db.Conversations.AddAsync(conversation, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Created conversation {ConversationId} for listing {ListingId} (guest={GuestId}, host={HostId})",
                conversation.Id,
                listing.Id,
                guestId,
                listing.HostId);
        }

        var sendResult = await SendMessageCoreAsync(
            conversation,
            guestId,
            request.Message,
            clientMessageId: null,
            cancellationToken);

        if (!sendResult.IsSuccess)
        {
            return Fail<ConversationSummaryResponse>(sendResult.Error!);
        }

        var unreadCount = await db.Messages.CountAsync(
            m => m.ConversationId == conversation.Id && m.SenderId != guestId && m.ReadAt == null,
            cancellationToken);
        var bookingStatus = await bookingSeam.GetLatestBookingStatusAsync(conversation.ListingId, conversation.GuestId, cancellationToken);

        return Result<ConversationSummaryResponse>.Success(MapConversation(conversation, unreadCount, bookingStatus));
    }

    public async Task<Result<IReadOnlyList<ConversationSummaryResponse>>> GetConversationsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var conversations = await db.Conversations
            .AsNoTracking()
            .Where(c => c.GuestId == userId || c.HostId == userId)
            .OrderByDescending(c => c.LastMessageAt ?? c.CreatedAt)
            .ToListAsync(cancellationToken);

        var responses = new List<ConversationSummaryResponse>(conversations.Count);
        foreach (var conv in conversations)
        {
            var unread = await db.Messages
                .AsNoTracking()
                .CountAsync(m => m.ConversationId == conv.Id && m.SenderId != userId && m.ReadAt == null, cancellationToken);

            var bookingStatus = await bookingSeam.GetLatestBookingStatusAsync(conv.ListingId, conv.GuestId, cancellationToken);
            responses.Add(MapConversation(conv, unread, bookingStatus));
        }

        return Result<IReadOnlyList<ConversationSummaryResponse>>.Success(responses);
    }

    public async Task<Result<IReadOnlyList<ChatMessageResponse>>> GetMessagesAsync(
        Guid conversationId,
        Guid requesterId,
        Guid? beforeMessageId,
        Guid? afterMessageId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var conv = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);
        if (conv is null)
        {
            return Fail<IReadOnlyList<ChatMessageResponse>>("conversation_not_found", "Conversation not found.", ErrorType.NotFound);
        }

        if (!conv.IsParticipant(requesterId))
        {
            return Fail<IReadOnlyList<ChatMessageResponse>>("conversation_forbidden", "Only conversation participants can read messages.", ErrorType.Forbidden);
        }

        limit = limit <= 0 ? 50 : Math.Min(limit, 100);
        IQueryable<ChatMessage> query = db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId);

        if (beforeMessageId.HasValue)
        {
            var anchor = await db.Messages.AsNoTracking().FirstOrDefaultAsync(
                m => m.Id == beforeMessageId.Value && m.ConversationId == conversationId, cancellationToken);
            if (anchor is not null)
            {
                query = query.Where(m => m.CreatedAt < anchor.CreatedAt || (m.CreatedAt == anchor.CreatedAt && m.Id != anchor.Id));
            }
        }
        else if (afterMessageId.HasValue)
        {
            var anchor = await db.Messages.AsNoTracking().FirstOrDefaultAsync(
                m => m.Id == afterMessageId.Value && m.ConversationId == conversationId, cancellationToken);
            if (anchor is not null)
            {
                query = query.Where(m => m.CreatedAt > anchor.CreatedAt);
            }
        }

        var items = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return Result<IReadOnlyList<ChatMessageResponse>>.Success(items.Select(MapMessage).ToArray());
    }

    public async Task<Result<ChatMessageResponse>> SendMessageAsync(
        Guid conversationId,
        Guid senderId,
        string text,
        string? clientMessageId,
        CancellationToken cancellationToken = default)
    {
        var conv = await db.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);
        if (conv is null)
        {
            return Fail<ChatMessageResponse>("conversation_not_found", "Conversation not found.", ErrorType.NotFound);
        }

        if (!conv.IsParticipant(senderId))
        {
            return Fail<ChatMessageResponse>("conversation_forbidden", "You are not a participant of this conversation.", ErrorType.Forbidden);
        }

        return await SendMessageCoreAsync(conv, senderId, text, clientMessageId, cancellationToken);
    }

    public async Task<Result<int>> MarkReadAsync(
        Guid conversationId,
        Guid readerId,
        Guid lastMessageId,
        CancellationToken cancellationToken = default)
    {
        var conv = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);
        if (conv is null)
        {
            return Fail<int>("conversation_not_found", "Conversation not found.", ErrorType.NotFound);
        }

        if (!conv.IsParticipant(readerId))
        {
            return Fail<int>("conversation_forbidden", "You are not a participant of this conversation.", ErrorType.Forbidden);
        }

        var targetMsg = await db.Messages.AsNoTracking().FirstOrDefaultAsync(
            m => m.Id == lastMessageId && m.ConversationId == conversationId, cancellationToken);
        var cutoff = targetMsg?.CreatedAt ?? clock.UtcNow;

        var unread = await db.Messages
            .Where(m => m.ConversationId == conversationId
                && m.SenderId != readerId
                && m.ReadAt == null
                && m.CreatedAt <= cutoff)
            .ToListAsync(cancellationToken);

        if (unread.Count == 0)
        {
            return Result<int>.Success(0);
        }

        var now = clock.UtcNow;
        foreach (var msg in unread)
        {
            msg.MarkRead(now);
        }

        await db.SaveChangesAsync(cancellationToken);

        var otherId = conv.OtherParticipant(readerId);
        await hubContext.Clients.Group(ChatHub.UserGroup(otherId)).SendAsync("MessageRead", new
        {
            conversation_id = conversationId,
            reader_id = readerId,
            last_message_id = lastMessageId,
            read_at = now
        }, cancellationToken);

        logger.LogInformation(
            "Marked {MarkedCount} message(s) read in conversation {ConversationId} by user {UserId}",
            unread.Count,
            conversationId,
            readerId);
        return Result<int>.Success(unread.Count);
    }

    public async Task<HostResponseStatsDto> GetHostResponseStatsAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var windowStart = clock.UtcNow.AddDays(-30);
        var threads = await db.Conversations
            .AsNoTracking()
            .Where(c => c.HostId == hostId && c.FirstGuestMessageAt != null && c.FirstGuestMessageAt >= windowStart)
            .ToListAsync(cancellationToken);

        if (threads.Count == 0)
        {
            return new HostResponseStatsDto(null, null);
        }

        var repliedTimes = threads
            .Where(t => t.ResponseTimeMinutes.HasValue)
            .Select(t => t.ResponseTimeMinutes!.Value)
            .OrderBy(m => m)
            .ToList();

        var responseRate = Math.Round((decimal)repliedTimes.Count / threads.Count * 100m, 1);
        double? medianMinutes = null;
        if (repliedTimes.Count > 0)
        {
            var mid = repliedTimes.Count / 2;
            medianMinutes = repliedTimes.Count % 2 == 1
                ? repliedTimes[mid]
                : (repliedTimes[mid - 1] + repliedTimes[mid]) / 2.0;
        }

        return new HostResponseStatsDto(responseRate, medianMinutes);
    }

    public Task PushNotificationAsync(
        Guid userId,
        object notificationPayload,
        CancellationToken cancellationToken = default)
    {
        return hubContext.Clients
            .Group(ChatHub.UserGroup(userId))
            .SendAsync("NotificationReceived", notificationPayload, cancellationToken);
    }

    private async Task<Result<ChatMessageResponse>> SendMessageCoreAsync(
        Conversation conv,
        Guid senderId,
        string text,
        string? clientMessageId,
        CancellationToken cancellationToken)
    {
        // Idempotent retry on clientMessageId
        if (!string.IsNullOrWhiteSpace(clientMessageId))
        {
            var normalizedClientId = clientMessageId.Trim();
            var existing = await db.Messages.AsNoTracking().FirstOrDefaultAsync(
                m => m.ConversationId == conv.Id && m.ClientMessageId == normalizedClientId,
                cancellationToken);
            if (existing is not null)
            {
                return Result<ChatMessageResponse>.Success(MapMessage(existing));
            }
        }

        if (!rateLimiter.TryAcquire(senderId))
        {
            logger.LogWarning(
                "Chat rate limit exceeded for sender {UserId} in conversation {ConversationId}",
                senderId,
                conv.Id);
            return Fail<ChatMessageResponse>(
                "rate_limit_exceeded",
                "Too many messages sent. Maximum 20 messages per 10 seconds.",
                ErrorType.Failure);
        }

        var hasConfirmed = await bookingSeam.HasConfirmedBookingAsync(conv.ListingId, conv.GuestId, cancellationToken);
        var (maskedText, wasMasked) = ContactInfoMasker.MaskIfNeeded(text, hasConfirmed);

        var now = clock.UtcNow;
        ChatMessage message;
        try
        {
            message = ChatMessage.Create(conv.Id, senderId, clientMessageId, maskedText, wasMasked, now);
        }
        catch (DomainException ex)
        {
            return Fail<ChatMessageResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        // Save to DB first before broadcasting over SignalR
        conv.RecordMessage(senderId, message.Body, now);
        await db.Messages.AddAsync(message, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var dto = MapMessage(message);
        var recipientId = conv.OtherParticipant(senderId);

        await hubContext.Clients.Group(ChatHub.UserGroup(recipientId))
            .SendAsync("MessageReceived", dto, cancellationToken);

        var unreadCount = await db.Messages.AsNoTracking()
            .CountAsync(m => m.ConversationId == conv.Id && m.SenderId != recipientId && m.ReadAt == null, cancellationToken);

        await hubContext.Clients.Group(ChatHub.UserGroup(recipientId))
            .SendAsync("UnreadCountChanged", new { conversation_id = conv.Id, unread_count = unreadCount }, cancellationToken);

        await publisher.Publish(
            new MessageSent(message.Id, conv.Id, senderId, recipientId, conv.ListingId, now),
            cancellationToken);

        logger.LogInformation("Saved and broadcast message {MessageId} in conversation {ConversationId}", message.Id, conv.Id);
        return Result<ChatMessageResponse>.Success(dto);
    }

    private static ConversationSummaryResponse MapConversation(Conversation c, int unreadCount, string? bookingStatus) => new(
        c.Id, c.ListingId, c.GuestId, c.HostId, c.LastMessagePreview, c.LastMessageAt, unreadCount, bookingStatus);

    private static ChatMessageResponse MapMessage(ChatMessage m) => new(
        m.Id, m.ConversationId, m.SenderId, m.ClientMessageId, m.Body, m.WasMasked, m.ReadAt, m.CreatedAt);

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
