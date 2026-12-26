using StayFlow.SharedKernel.Common;

namespace StayFlow.SharedKernel.Outbox;

public interface IOutboxStore
{
    Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxMessage>> GetPendingBatchAsync(
        int batchSize,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PagedResult<OutboxMessage>> GetDeadLetteredAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
