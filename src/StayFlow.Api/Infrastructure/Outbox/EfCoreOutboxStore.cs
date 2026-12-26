using Microsoft.EntityFrameworkCore;
using StayFlow.Api.Infrastructure.Persistence;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.Api.Infrastructure.Outbox;

public sealed class EfCoreOutboxStore : IOutboxStore
{
    private readonly InfraDbContext _dbContext;

    public EfCoreOutboxStore(InfraDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        await _dbContext.OutboxMessages.AddAsync(message, cancellationToken);
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetPendingBatchAsync(
        int batchSize,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.OutboxMessages
            .Where(m => m.Status == OutboxMessageStatus.Pending
                && (m.NextRetryAt == null || m.NextRetryAt <= utcNow))
            .OrderBy(m => m.OccurredAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return _dbContext.OutboxMessages
            .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
    }

    public async Task<PagedResult<OutboxMessage>> GetDeadLetteredAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.OutboxMessages
            .AsNoTracking()
            .Where(m => m.Status == OutboxMessageStatus.DeadLettered)
            .OrderByDescending(m => m.DeadLetteredAt)
            .ThenByDescending(m => m.OccurredAt);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResult<OutboxMessage>(items, page, pageSize, totalCount, totalPages);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _dbContext.SaveChangesAsync(cancellationToken);
    }
}
