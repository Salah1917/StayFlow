using System.Text.Json.Serialization;

namespace StayFlow.Modules.Payments.Contracts;

public sealed record CheckoutRequest(
    [property: JsonPropertyName("booking_id")] Guid BookingId);

public sealed record CheckoutResponse(
    [property: JsonPropertyName("payment_id")] Guid PaymentId,
    [property: JsonPropertyName("booking_id")] Guid BookingId,
    [property: JsonPropertyName("client_secret")] string ClientSecret,
    [property: JsonPropertyName("payment_intent_id")] string PaymentIntentId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("currency")] string Currency);

public sealed record WebhookResult(
    [property: JsonPropertyName("event_id")] string EventId,
    [property: JsonPropertyName("processed")] bool Processed,
    [property: JsonPropertyName("duplicate")] bool Duplicate);

public sealed record HostEarningsSummaryResponse(
    [property: JsonPropertyName("pending")] long Pending,
    [property: JsonPropertyName("available")] long Available,
    [property: JsonPropertyName("paid_out")] long PaidOut,
    [property: JsonPropertyName("total_earned")] long TotalEarned,
    [property: JsonPropertyName("currency")] string Currency);

public sealed record HostEarningsTransactionResponse(
    [property: JsonPropertyName("payment_id")] Guid PaymentId,
    [property: JsonPropertyName("booking_id")] Guid BookingId,
    [property: JsonPropertyName("date")] DateTimeOffset Date,
    [property: JsonPropertyName("gross")] long Gross,
    [property: JsonPropertyName("fees")] long Fees,
    [property: JsonPropertyName("net")] long Net,
    [property: JsonPropertyName("refunded")] long Refunded,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("state")] string State);

public sealed record HostPayoutResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("external_transfer_id")] string? ExternalTransferId,
    [property: JsonPropertyName("failure_count")] int FailureCount,
    [property: JsonPropertyName("last_error")] string? LastError,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("completed_at")] DateTimeOffset? CompletedAt);

public sealed record ReportIssueRequest(
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("photo_urls")] IReadOnlyList<string>? PhotoUrls);

public sealed record ResolveDisputeRequest(
    [property: JsonPropertyName("resolution")] string Resolution,
    [property: JsonPropertyName("amount")] long? Amount,
    [property: JsonPropertyName("notes")] string? Notes);

public sealed record DisputeResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("booking_id")] Guid BookingId,
    [property: JsonPropertyName("payment_id")] Guid PaymentId,
    [property: JsonPropertyName("guest_id")] Guid GuestId,
    [property: JsonPropertyName("host_id")] Guid HostId,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("photo_urls")] IReadOnlyList<string> PhotoUrls,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("resolution")] string? Resolution,
    [property: JsonPropertyName("refund_amount")] long? RefundAmount,
    [property: JsonPropertyName("resolved_by_admin_id")] Guid? ResolvedByAdminId,
    [property: JsonPropertyName("admin_notes")] string? AdminNotes,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("resolved_at")] DateTimeOffset? ResolvedAt);
