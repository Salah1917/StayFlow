using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Payments.Domain;

public enum RefundStatus
{
    Pending,
    Succeeded,
    Failed
}

public sealed class Refund : Entity<Guid>
{
    public const int MaxReasonLength = 500;
    public const int MaxProviderRefundIdLength = 200;

    private Refund()
    {
        Currency = Money.DefaultCurrency;
        Reason = string.Empty;
    }

    private Refund(
        Guid id,
        Guid paymentId,
        Guid bookingId,
        long amount,
        string currency,
        string reason,
        string? providerRefundId,
        RefundStatus status,
        DateTimeOffset now)
        : base(id)
    {
        PaymentId = paymentId;
        BookingId = bookingId;
        Amount = amount;
        Currency = currency;
        Reason = reason;
        ProviderRefundId = providerRefundId;
        Status = status;
        CreatedAt = now;
        ConfirmedAt = status == RefundStatus.Succeeded ? now : null;
    }

    public Guid PaymentId { get; private set; }
    public Guid BookingId { get; private set; }
    public long Amount { get; private set; }
    public string Currency { get; private set; }
    public string Reason { get; private set; }
    public string? ProviderRefundId { get; private set; }
    public RefundStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    public static Refund CreateSucceeded(
        Guid paymentId,
        Guid bookingId,
        long amount,
        string currency,
        string reason,
        string providerRefundId,
        DateTimeOffset now)
    {
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? "refund" : reason.Trim();
        if (trimmedReason.Length > MaxReasonLength)
        {
            trimmedReason = trimmedReason[..MaxReasonLength];
        }

        return new Refund(
            Guid.NewGuid(),
            paymentId,
            bookingId,
            amount,
            Money.Of(amount, currency).Currency,
            trimmedReason,
            providerRefundId,
            RefundStatus.Succeeded,
            now);
    }

    public static Refund CreateFailed(
        Guid paymentId,
        Guid bookingId,
        long amount,
        string currency,
        string reason,
        DateTimeOffset now) =>
        new(
            Guid.NewGuid(),
            paymentId,
            bookingId,
            amount,
            Money.Of(amount, currency).Currency,
            string.IsNullOrWhiteSpace(reason) ? "refund_failed" : reason.Trim()[..Math.Min(reason.Trim().Length, MaxReasonLength)],
            null,
            RefundStatus.Failed,
            now);
}

public enum PayoutStatus
{
    Pending,
    Succeeded,
    Failed
}

public sealed class HostPayout : Entity<Guid>
{
    private HostPayout()
    {
        Currency = Money.DefaultCurrency;
        PayoutMethodToken = string.Empty;
        IdempotencyKey = string.Empty;
    }

    private HostPayout(
        Guid id,
        Guid hostId,
        long amount,
        string currency,
        string payoutMethodToken,
        string idempotencyKey,
        DateTimeOffset now)
        : base(id)
    {
        HostId = hostId;
        Amount = amount;
        Currency = currency;
        PayoutMethodToken = payoutMethodToken;
        IdempotencyKey = idempotencyKey;
        Status = PayoutStatus.Pending;
        FailureCount = 0;
        CreatedAt = now;
    }

    public Guid HostId { get; private set; }
    public long Amount { get; private set; }
    public string Currency { get; private set; }
    public string PayoutMethodToken { get; private set; }
    public string IdempotencyKey { get; private set; }
    public string? ExternalTransferId { get; private set; }
    public PayoutStatus Status { get; private set; }
    public int FailureCount { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public static HostPayout CreatePending(
        Guid hostId,
        long amount,
        string currency,
        string payoutMethodToken,
        string idempotencyKey,
        DateTimeOffset now) =>
        new(
            Guid.NewGuid(),
            hostId,
            amount,
            Money.Of(amount, currency).Currency,
            payoutMethodToken,
            idempotencyKey,
            now);

    public void MarkSucceeded(string externalTransferId, DateTimeOffset now)
    {
        Status = PayoutStatus.Succeeded;
        ExternalTransferId = externalTransferId;
        CompletedAt = now;
        LastError = null;
    }

    public int RecordFailure(string error)
    {
        Status = PayoutStatus.Failed;
        FailureCount++;
        LastError = string.IsNullOrWhiteSpace(error)
            ? "payout_failed"
            : error.Trim()[..Math.Min(error.Trim().Length, 500)];
        return FailureCount;
    }
}

public enum DisputeStatus
{
    Open,
    Resolved
}

public enum DisputeResolutionKind
{
    Release,
    RefundFull,
    RefundPartial
}

public sealed class Dispute : Entity<Guid>
{
    public const int MaxDescriptionLength = 2000;

    private Dispute()
    {
        Description = string.Empty;
        PhotoUrlsJson = "[]";
    }

    private Dispute(
        Guid id,
        Guid bookingId,
        Guid paymentId,
        Guid guestId,
        Guid hostId,
        string description,
        string photoUrlsJson,
        DateTimeOffset now)
        : base(id)
    {
        BookingId = bookingId;
        PaymentId = paymentId;
        GuestId = guestId;
        HostId = hostId;
        Description = description;
        PhotoUrlsJson = photoUrlsJson;
        Status = DisputeStatus.Open;
        CreatedAt = now;
    }

    public Guid BookingId { get; private set; }
    public Guid PaymentId { get; private set; }
    public Guid GuestId { get; private set; }
    public Guid HostId { get; private set; }
    public string Description { get; private set; }
    public string PhotoUrlsJson { get; private set; }
    public DisputeStatus Status { get; private set; }
    public DisputeResolutionKind? Resolution { get; private set; }
    public long? RefundAmount { get; private set; }
    public Guid? ResolvedByAdminId { get; private set; }
    public string? AdminNotes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public static Dispute Open(
        Guid bookingId,
        Guid paymentId,
        Guid guestId,
        Guid hostId,
        string description,
        string photoUrlsJson,
        DateTimeOffset now)
    {
        var trimmed = (description ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxDescriptionLength)
        {
            throw new DomainException($"Dispute description must be between 1 and {MaxDescriptionLength} characters.");
        }

        return new Dispute(Guid.NewGuid(), bookingId, paymentId, guestId, hostId, trimmed, photoUrlsJson, now);
    }

    public void Resolve(
        DisputeResolutionKind resolution,
        long refundAmount,
        Guid adminUserId,
        string? notes,
        DateTimeOffset now)
    {
        if (Status != DisputeStatus.Open)
        {
            throw new DomainException("Dispute has already been resolved.");
        }

        Status = DisputeStatus.Resolved;
        Resolution = resolution;
        RefundAmount = refundAmount;
        ResolvedByAdminId = adminUserId;
        AdminNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ResolvedAt = now;
    }
}

public sealed class WebhookEvent
{
    public string EventId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; set; }
}
