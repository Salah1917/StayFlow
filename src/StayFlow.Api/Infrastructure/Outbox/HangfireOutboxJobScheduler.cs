using Hangfire;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.Api.Infrastructure.Outbox;

public sealed class HangfireOutboxJobScheduler : IOutboxJobScheduler
{
    private readonly IBackgroundJobClient _backgroundJobs;

    public HangfireOutboxJobScheduler(IBackgroundJobClient backgroundJobs)
    {
        _backgroundJobs = backgroundJobs;
    }

    public string EnqueueProcessMessage(Guid outboxMessageId)
    {
        return _backgroundJobs.Enqueue<OutboxProcessor>(
            processor => processor.ProcessMessageAsync(outboxMessageId, CancellationToken.None));
    }

    public string EnqueueProcessPendingBatch()
    {
        return _backgroundJobs.Enqueue<OutboxProcessor>(
            processor => processor.ProcessPendingBatchAsync(CancellationToken.None));
    }
}
