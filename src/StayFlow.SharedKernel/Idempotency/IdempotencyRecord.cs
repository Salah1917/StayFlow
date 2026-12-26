using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.SharedKernel.Idempotency;

/// <summary>
/// Persisted idempotent HTTP response keyed by <c>(UserId, Key)</c>.
/// </summary>
public sealed class IdempotencyRecord : Entity<Guid>
{
    private IdempotencyRecord()
    {
        UserId = string.Empty;
        Key = string.Empty;
        Method = string.Empty;
        Path = string.Empty;
        RequestHash = string.Empty;
        ContentType = "application/json";
        ResponseBody = [];
    }

    private IdempotencyRecord(
        Guid id,
        string userId,
        string key,
        string method,
        string path,
        string requestHash,
        int statusCode,
        string contentType,
        byte[] responseBody,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
        : base(id)
    {
        UserId = Guard.ThrowIfNullOrWhiteSpace(userId, nameof(userId));
        Key = Guard.ThrowIfNullOrWhiteSpace(key, nameof(key));
        Method = Guard.ThrowIfNullOrWhiteSpace(method, nameof(method));
        Path = Guard.ThrowIfNullOrWhiteSpace(path, nameof(path));
        RequestHash = Guard.ThrowIfNullOrWhiteSpace(requestHash, nameof(requestHash));
        StatusCode = statusCode;
        ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/json" : contentType;
        ResponseBody = responseBody ?? [];
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public string UserId { get; private set; }

    public string Key { get; private set; }

    public string Method { get; private set; }

    public string Path { get; private set; }

    public string RequestHash { get; private set; }

    public int StatusCode { get; private set; }

    public string ContentType { get; private set; }

    public byte[] ResponseBody { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsExpired(DateTimeOffset utcNow) => ExpiresAt <= utcNow;

    public static IdempotencyRecord Create(
        Guid id,
        string userId,
        string key,
        string method,
        string path,
        string requestHash,
        int statusCode,
        string contentType,
        byte[] responseBody,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Idempotency record ID cannot be empty.", nameof(id));
        }

        return new IdempotencyRecord(
            id,
            userId,
            key,
            method,
            path,
            requestHash,
            statusCode,
            contentType,
            responseBody,
            createdAt,
            expiresAt);
    }
}
