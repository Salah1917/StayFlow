using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.SharedKernel.Outbox;

/// <summary>
/// Transactional outbox record for guaranteed at-least-once domain event delivery
/// with retry tracking, dead-lettering, and admin replay support.
/// </summary>
public sealed class OutboxMessage : Entity<Guid>
{
    public const int DefaultMaxRetries = 5;
    private const int MaxErrorLength = 2000;

    private OutboxMessage()
    {
        EventType = string.Empty;
        Payload = string.Empty;
    }

    private OutboxMessage(
        Guid id,
        string eventType,
        string payload,
        DateTimeOffset occurredAt,
        string? correlationId,
        string? traceParent,
        string? traceState)
        : base(id)
    {
        EventType = Guard.ThrowIfNullOrWhiteSpace(eventType, nameof(eventType));
        Payload = Guard.ThrowIfNullOrWhiteSpace(payload, nameof(payload));
        OccurredAt = occurredAt;
        CorrelationId = correlationId;
        TraceParent = traceParent;
        TraceState = traceState;
        Status = OutboxMessageStatus.Pending;
        RetryCount = 0;
        NextRetryAt = occurredAt;
    }

    public string EventType { get; private set; }

    public string Payload { get; private set; }

    public string? CorrelationId { get; private set; }

    public string? TraceParent { get; private set; }

    public string? TraceState { get; private set; }

    public OutboxMessageStatus Status { get; private set; }

    public int RetryCount { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public DateTimeOffset? DeadLetteredAt { get; private set; }

    public DateTimeOffset? NextRetryAt { get; private set; }

    public static OutboxMessage Create(
        Guid id,
        string eventType,
        string payload,
        DateTimeOffset occurredAt,
        string? correlationId = null,
        string? traceParent = null,
        string? traceState = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Outbox message ID cannot be empty.", nameof(id));
        }

        return new OutboxMessage(
            id,
            eventType,
            payload,
            occurredAt,
            correlationId,
            traceParent,
            traceState);
    }

    public Result MarkProcessed(DateTimeOffset processedAt)
    {
        if (Status == OutboxMessageStatus.Processed)
        {
            return Result.Success();
        }

        if (Status == OutboxMessageStatus.DeadLettered)
        {
            return Result.Failure(new Error(
                "invalid_outbox_transition",
                "Cannot mark a dead-lettered outbox message as processed without replaying it first.",
                ErrorType.Conflict));
        }

        Status = OutboxMessageStatus.Processed;
        ProcessedAt = processedAt;
        NextRetryAt = null;
        LastError = null;
        return Result.Success();
    }

    /// <summary>
    /// Records a dispatch failure. Returns <c>true</c> if the message exceeded
    /// <paramref name="maxRetries"/> and transitioned to <see cref="OutboxMessageStatus.DeadLettered"/>.
    /// </summary>
    public Result<bool> RecordFailure(string error, DateTimeOffset failedAt, int maxRetries = DefaultMaxRetries)
    {
        if (maxRetries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetries), "Max retries must be positive.");
        }

        if (Status != OutboxMessageStatus.Pending)
        {
            return Result<bool>.Failure(new Error(
                "invalid_outbox_transition",
                $"Cannot record failure on an outbox message in '{Status}' status.",
                ErrorType.Conflict));
        }

        RetryCount++;
        LastError = Truncate(string.IsNullOrWhiteSpace(error) ? "Unknown outbox processing error." : error);

        if (RetryCount >= maxRetries)
        {
            Status = OutboxMessageStatus.DeadLettered;
            DeadLetteredAt = failedAt;
            NextRetryAt = null;
            return Result<bool>.Success(true);
        }

        var backoffSeconds = Math.Min(300, Math.Pow(2, RetryCount) * 5);
        NextRetryAt = failedAt.AddSeconds(backoffSeconds);
        return Result<bool>.Success(false);
    }

    /// <summary>
    /// Resets a dead-lettered message back to pending so it can be re-processed.
    /// </summary>
    public Result Replay(DateTimeOffset replayedAt)
    {
        if (Status != OutboxMessageStatus.DeadLettered)
        {
            return Result.Failure(new Error(
                "invalid_outbox_transition",
                "Only dead-lettered outbox messages can be replayed.",
                ErrorType.Conflict));
        }

        Status = OutboxMessageStatus.Pending;
        RetryCount = 0;
        LastError = null;
        DeadLetteredAt = null;
        ProcessedAt = null;
        NextRetryAt = replayedAt;
        return Result.Success();
    }

    private static string Truncate(string value) =>
        value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
}
