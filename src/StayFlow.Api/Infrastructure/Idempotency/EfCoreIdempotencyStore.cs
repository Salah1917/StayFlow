using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using StayFlow.Api.Infrastructure.Persistence;
using StayFlow.SharedKernel.Idempotency;

namespace StayFlow.Api.Infrastructure.Idempotency;

/// <summary>
/// Persists completed idempotency records in PostgreSQL (<c>infra.idempotency_records</c>)
/// and optionally caches them in Redis for fast duplicate lookup.
/// </summary>
public sealed class EfCoreIdempotencyStore : IIdempotencyStore
{
    private readonly InfraDbContext _dbContext;
    private readonly IConnectionMultiplexer? _redis;

    public EfCoreIdempotencyStore(
        InfraDbContext dbContext,
        IConnectionMultiplexer? redis = null)
    {
        _dbContext = dbContext;
        _redis = redis;
    }

    public async Task<IdempotencyRecord?> GetAsync(
        string userId,
        string key,
        CancellationToken cancellationToken = default)
    {
        if (_redis is not null && _redis.IsConnected)
        {
            try
            {
                var cached = await _redis.GetDatabase().StringGetAsync(CacheKey(userId, key));
                if (cached.HasValue)
                {
                    var dto = JsonSerializer.Deserialize<CachedRecord>(cached.ToString());
                    if (dto is not null)
                    {
                        return IdempotencyRecord.Create(
                            dto.Id,
                            dto.UserId,
                            dto.Key,
                            dto.Method,
                            dto.Path,
                            dto.RequestHash,
                            dto.StatusCode,
                            dto.ContentType,
                            dto.ResponseBody,
                            dto.CreatedAt,
                            dto.ExpiresAt);
                    }
                }
            }
            catch
            {
                // Fall back to DB if Redis read fails.
            }
        }

        return await _dbContext.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.UserId == userId && r.Key == key, cancellationToken);
    }

    public async Task SaveAsync(IdempotencyRecord record, CancellationToken cancellationToken = default)
    {
        var existing = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(r => r.UserId == record.UserId && r.Key == record.Key, cancellationToken);

        if (existing is not null)
        {
            _dbContext.IdempotencyRecords.Remove(existing);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        await _dbContext.IdempotencyRecords.AddAsync(record, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (_redis is not null && _redis.IsConnected)
        {
            try
            {
                var ttl = record.ExpiresAt - record.CreatedAt;
                if (ttl > TimeSpan.Zero)
                {
                    var payload = JsonSerializer.Serialize(new CachedRecord(
                        record.Id,
                        record.UserId,
                        record.Key,
                        record.Method,
                        record.Path,
                        record.RequestHash,
                        record.StatusCode,
                        record.ContentType,
                        record.ResponseBody,
                        record.CreatedAt,
                        record.ExpiresAt));

                    await _redis.GetDatabase().StringSetAsync(CacheKey(record.UserId, record.Key), payload, ttl);
                }
            }
            catch
            {
                // DB persistence succeeded; Redis cache is best-effort.
            }
        }
    }

    private static RedisKey CacheKey(string userId, string key) => $"idempotency:response:{userId}:{key}";

    private sealed record CachedRecord(
        Guid Id,
        string UserId,
        string Key,
        string Method,
        string Path,
        string RequestHash,
        int StatusCode,
        string ContentType,
        byte[] ResponseBody,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt);
}
