using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.Modules.Booking.Services;

public sealed class NullOutboxStore : IOutboxStore
{
    public Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<OutboxMessage>> GetPendingBatchAsync(int batchSize, DateTimeOffset utcNow, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OutboxMessage>>([]);

    public Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<OutboxMessage?>(null);

    public Task<PagedResult<OutboxMessage>> GetDeadLetteredAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PagedResult<OutboxMessage>([], page, pageSize, 0, 0));

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class NullOutboxJobScheduler : IOutboxJobScheduler
{
    public string EnqueueProcessMessage(Guid outboxMessageId) => string.Empty;

    public string EnqueueProcessPendingBatch() => string.Empty;
}

public sealed class NullUserProfileSnapshotProvider : IUserProfileSnapshotProvider
{
    public Task<UserProfileSnapshot?> GetProfileSnapshotAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<UserProfileSnapshot?>(null);
}
