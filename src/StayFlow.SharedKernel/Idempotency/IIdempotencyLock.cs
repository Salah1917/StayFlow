namespace StayFlow.SharedKernel.Idempotency;

public interface IIdempotencyLock
{
    Task<IIdempotencyLockHandle?> TryAcquireAsync(
        string userId,
        string key,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);
}

public interface IIdempotencyLockHandle : IAsyncDisposable
{
}
