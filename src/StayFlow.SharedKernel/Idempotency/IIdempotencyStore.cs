namespace StayFlow.SharedKernel.Idempotency;

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> GetAsync(string userId, string key, CancellationToken cancellationToken = default);

    Task SaveAsync(IdempotencyRecord record, CancellationToken cancellationToken = default);
}
