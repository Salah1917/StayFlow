using System.Text.Json.Serialization;

namespace StayFlow.Modules.Notifications.Contracts;

public sealed record NotificationResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("user_id")] Guid UserId,
    [property: JsonPropertyName("channel")] string Channel,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("recipient_email")] string RecipientEmail,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("body")] string Body,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("is_read")] bool IsRead,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("sent_at")] DateTimeOffset? SentAt,
    [property: JsonPropertyName("retry_count")] int RetryCount);

public sealed record UpdateNotificationPreferencesRequest(
    [property: JsonPropertyName("email_enabled")] bool EmailEnabled,
    [property: JsonPropertyName("promotional_emails_enabled")] bool PromotionalEmailsEnabled,
    [property: JsonPropertyName("language")] string Language);

public sealed record NotificationPreferenceResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("user_id")] Guid UserId,
    [property: JsonPropertyName("email_enabled")] bool EmailEnabled,
    [property: JsonPropertyName("promotional_emails_enabled")] bool PromotionalEmailsEnabled,
    [property: JsonPropertyName("language")] string Language,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt);

public sealed record NotificationsListResponse(
    [property: JsonPropertyName("data")] IReadOnlyList<NotificationResponse> Data,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("unread_count")] int UnreadCount);
