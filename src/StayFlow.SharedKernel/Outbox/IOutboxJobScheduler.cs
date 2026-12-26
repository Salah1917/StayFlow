namespace StayFlow.SharedKernel.Outbox;

public interface IOutboxJobScheduler
{
    string EnqueueProcessMessage(Guid outboxMessageId);

    string EnqueueProcessPendingBatch();
}
