namespace StayFlow.SharedKernel.Outbox;

/// <summary>
/// Lifecycle status of a transactional outbox message.
/// </summary>
public enum OutboxMessageStatus
{
    Pending = 0,
    Processed = 1,
    DeadLettered = 2
}
