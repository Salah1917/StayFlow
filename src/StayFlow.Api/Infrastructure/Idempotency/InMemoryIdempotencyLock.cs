using System.Collections.Concurrent;
using StayFlow.SharedKernel.Idempotency;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Api.Infrastructure.Idempotency;

/// <summary>
/// Single-process fallback lock used only in <c>Testing</c> or when Redis is not configured.
/// </summary>
public sealed class InMemoryIdempotencyLock : IIdempotencyLock
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _locks = new(StringComparer.Ordinal);
    private readonly IClock _clock;

    public InMemoryIdempotencyLock(IClock clock)
    {
        _clock = clock;
    }

    public Task<IIdempotencyLockHandle?> TryAcquireAsync(
        string userId,
        string key,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        var compositeKey = $"{userId}:{key}";
        var now = _clock.UtcNow;
        var expiresAt = now.Add(ttl);

        while (true)
        {
            if (_locks.TryGetValue(compositeKey, out var existingExpiry))
            {
                if (existingExpiry > now)
                {
                    return Task.FromResult<IIdempotencyLockHandle?>(null);
                }

                if (_locks.TryUpdate(compositeKey, expiresAt, existingExpiry))
                {
                    return Task.FromResult<IIdempotencyLockHandle?>(new InMemoryHandle(_locks, compositeKey, expiresAt));
                }
            }
            else if (_locks.TryAdd(compositeKey, expiresAt))
            {
                return Task.FromResult<IIdempotencyLockHandle?>(new InMemoryHandle(_locks, compositeKey, expiresAt));
            }
        }
    }

    private sealed class InMemoryHandle : IIdempotencyLockHandle
    {
        private readonly ConcurrentDictionary<string, DateTimeOffset> _locks;
        private readonly string _key;
        private readonly DateTimeOffset _expiresAt;

        public InMemoryHandle(
            ConcurrentDictionary<string, DateTimeOffset> locks,
            string key,
            DateTimeOffset expiresAt)
        {
            _locks = locks;
            _key = key;
            _expiresAt = expiresAt;
        }

        public ValueTask DisposeAsync()
        {
            _locks.TryRemove(new KeyValuePair<string, DateTimeOffset>(_key, _expiresAt));
            return ValueTask.CompletedTask;
        }
    }
}
