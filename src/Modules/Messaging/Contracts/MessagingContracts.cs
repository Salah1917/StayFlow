using System.Text.Json.Serialization;

namespace StayFlow.Modules.Messaging.Contracts;

public sealed record StartConversationRequest(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("message")] string Message);

public sealed record ConversationSummaryResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("guest_id")] Guid GuestId,
    [property: JsonPropertyName("host_id")] Guid HostId,
    [property: JsonPropertyName("last_message_preview")] string? LastMessagePreview,
    [property: JsonPropertyName("last_message_at")] DateTimeOffset? LastMessageAt,
    [property: JsonPropertyName("unread_count")] int UnreadCount,
    [property: JsonPropertyName("booking_status")] string? BookingStatus);

public sealed record ChatMessageResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("conversation_id")] Guid ConversationId,
    [property: JsonPropertyName("sender_id")] Guid SenderId,
    [property: JsonPropertyName("client_message_id")] string? ClientMessageId,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("was_masked")] bool WasMasked,
    [property: JsonPropertyName("read_at")] DateTimeOffset? ReadAt,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record HostResponseStatsDto(
    decimal? ResponseRatePercent,
    double? MedianResponseTimeMinutes);
