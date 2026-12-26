using StackExchange.Redis;
using StayFlow.SharedKernel.Idempotency;

namespace StayFlow.Api.Infrastructure.Idempotency;

/// <summary>
/// Distributed in-flight idempotency lock backed by Redis <c>SET NX PX</c> with
/// token-verified Lua release so expired locks are never released by stale workers.
/// </summary>
public sealed class RedisIdempotencyLock : IIdempotencyLock
{
    private const string ReleaseScript = """
        if redis.call("get", KEYS[1]) == ARGV[1] then
            return redis.call("del", KEYS[1])
        else
            return 0
        end
        """;

    private readonly IConnectionMultiplexer _redis;

    public RedisIdempotencyLock(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task<IIdempotencyLockHandle?> TryAcquireAsync(
        string userId,
        string key,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        var db = _redis.GetDatabase();
        var redisKey = (RedisKey)$"idempotency:lock:{userId}:{key}";
        var token = Guid.NewGuid().ToString("N");

        var acquired = await db.StringSetAsync(redisKey, token, ttl, When.NotExists);
        return acquired ? new RedisLockHandle(db, redisKey, token) : null;
    }

    private sealed class RedisLockHandle : IIdempotencyLockHandle
    {
        private readonly IDatabase _db;
        private readonly RedisKey _key;
        private readonly string _token;
        private int _disposed;

        public RedisLockHandle(IDatabase db, RedisKey key, string token)
        {
            _db = db;
            _key = key;
            _token = token;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await _db.ScriptEvaluateAsync(ReleaseScript, [_key], [_token]);
            }
            catch
            {
                // TTL will clean up if Redis is temporarily unreachable during release.
            }
        }
    }
}
