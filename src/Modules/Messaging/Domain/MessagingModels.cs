using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Messaging.Domain;

public sealed class Conversation : Entity<Guid>
{
    private Conversation()
    {
    }

    private Conversation(Guid id, Guid listingId, Guid guestId, Guid hostId, DateTimeOffset now)
        : base(id)
    {
        ListingId = listingId;
        GuestId = guestId;
        HostId = hostId;
        CreatedAt = now;
    }

    public Guid ListingId { get; private set; }
    public Guid GuestId { get; private set; }
    public Guid HostId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastMessageAt { get; private set; }
    public string? LastMessagePreview { get; private set; }
    public DateTimeOffset? FirstGuestMessageAt { get; private set; }
    public DateTimeOffset? FirstHostReplyAt { get; private set; }
    public double? ResponseTimeMinutes { get; private set; }

    public bool IsParticipant(Guid userId) => GuestId == userId || HostId == userId;

    public Guid OtherParticipant(Guid userId) => GuestId == userId ? HostId : GuestId;

    public static Conversation Create(Guid listingId, Guid guestId, Guid hostId, DateTimeOffset now)
    {
        if (listingId == Guid.Empty || guestId == Guid.Empty || hostId == Guid.Empty)
        {
            throw new DomainException("Listing, guest, and host IDs are required.");
        }
        if (guestId == hostId)
        {
            throw new DomainException("Cannot start a conversation with yourself.");
        }

        return new Conversation(Guid.NewGuid(), listingId, guestId, hostId, now);
    }

    public void RecordMessage(Guid senderId, string body, DateTimeOffset sentAt)
    {
        LastMessageAt = sentAt;
        var preview = body.Trim();
        LastMessagePreview = preview.Length <= 200 ? preview : preview[..200];

        if (senderId == GuestId && !FirstGuestMessageAt.HasValue)
        {
            FirstGuestMessageAt = sentAt;
        }
        else if (senderId == HostId && FirstGuestMessageAt.HasValue && !FirstHostReplyAt.HasValue)
        {
            FirstHostReplyAt = sentAt;
            ResponseTimeMinutes = Math.Max(0, (sentAt - FirstGuestMessageAt.Value).TotalMinutes);
        }
    }
}

public sealed class ChatMessage : Entity<Guid>
{
    public const int MaxBodyLength = 2000;

    private ChatMessage()
    {
        Body = string.Empty;
    }

    private ChatMessage(
        Guid id,
        Guid conversationId,
        Guid senderId,
        string? clientMessageId,
        string body,
        bool wasMasked,
        DateTimeOffset createdAt)
        : base(id)
    {
        ConversationId = conversationId;
        SenderId = senderId;
        ClientMessageId = clientMessageId;
        Body = body;
        WasMasked = wasMasked;
        CreatedAt = createdAt;
    }

    public Guid ConversationId { get; private set; }
    public Guid SenderId { get; private set; }
    public string? ClientMessageId { get; private set; }
    public string Body { get; private set; }
    public bool WasMasked { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ChatMessage Create(
        Guid conversationId,
        Guid senderId,
        string? clientMessageId,
        string body,
        bool wasMasked,
        DateTimeOffset now)
    {
        if (conversationId == Guid.Empty || senderId == Guid.Empty)
        {
            throw new DomainException("ConversationId and SenderId are required.");
        }

        var trimmed = (body ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxBodyLength)
        {
            throw new DomainException($"Message must be between 1 and {MaxBodyLength} characters.");
        }

        var normalizedClientId = string.IsNullOrWhiteSpace(clientMessageId) ? null : clientMessageId.Trim();
        return new ChatMessage(Guid.NewGuid(), conversationId, senderId, normalizedClientId, trimmed, wasMasked, now);
    }

    public void MarkRead(DateTimeOffset readAt)
    {
        ReadAt ??= readAt;
    }
}
