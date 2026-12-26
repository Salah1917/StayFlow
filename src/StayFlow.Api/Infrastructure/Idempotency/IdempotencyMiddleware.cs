using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.SharedKernel.Idempotency;
using StayFlow.SharedKernel.Identity;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Api.Infrastructure.Idempotency;

/// <summary>
/// Enforces <c>Idempotency-Key</c> semantics on endpoints marked with
/// <see cref="RequiresIdempotencyAttribute"/>:
/// <list type="bullet">
///   <item><description>Missing header returns <c>400 Bad Request</c>.</description></item>
///   <item><description>Concurrent in-flight duplicate returns <c>409 Conflict</c> with <c>Retry-After</c>.</description></item>
///   <item><description>Completed request with matching payload hash replays the stored response.</description></item>
///   <item><description>Completed request with different payload hash returns <c>422 Unprocessable Entity</c>.</description></item>
/// </list>
/// </summary>
public sealed class IdempotencyMiddleware
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";
    private static readonly TimeSpan InFlightLockTtl = TimeSpan.FromSeconds(30);

    private readonly RequestDelegate _next;
    private readonly ILogger<IdempotencyMiddleware> _logger;

    public IdempotencyMiddleware(
        RequestDelegate next,
        ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(
        HttpContext context,
        IIdempotencyStore store,
        IIdempotencyLock idempotencyLock,
        ICurrentUser currentUser,
        IClock clock)
    {
        var metadata = context.GetEndpoint()?.Metadata.GetMetadata<RequiresIdempotencyAttribute>();
        if (metadata is null)
        {
            await _next(context);
            return;
        }

        var idempotencyKey = context.Request.Headers[IdempotencyKeyHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status400BadRequest,
                "missing_idempotency_key",
                "The Idempotency-Key header is required for this endpoint.");
            return;
        }

        idempotencyKey = idempotencyKey.Trim();
        var userScope = ResolveUserScope(context, currentUser);
        var requestHash = await ComputeRequestHashAsync(context.Request, context.RequestAborted);
        var now = clock.UtcNow;

        var existing = await store.GetAsync(userScope, idempotencyKey, context.RequestAborted);
        if (existing is not null && !existing.IsExpired(now))
        {
            await ReplayOrRejectMismatchAsync(context, existing, requestHash);
            return;
        }

        await using var lockHandle = await idempotencyLock.TryAcquireAsync(
            userScope,
            idempotencyKey,
            InFlightLockTtl,
            context.RequestAborted);

        if (lockHandle is null)
        {
            _logger.LogWarning(
                "Concurrent duplicate request rejected for {Method} {Path} (UserScope: {UserScope}, Key: {IdempotencyKey})",
                context.Request.Method,
                context.Request.Path,
                userScope,
                idempotencyKey);

            context.Response.Headers.RetryAfter = "2";
            await WriteProblemAsync(
                context,
                StatusCodes.Status409Conflict,
                "idempotency_request_in_flight",
                "A request with this Idempotency-Key is currently being processed. Please retry shortly.");
            return;
        }

        // Re-check after lock acquisition in case the previous request finished just before we acquired the lock.
        existing = await store.GetAsync(userScope, idempotencyKey, context.RequestAborted);
        if (existing is not null && !existing.IsExpired(now))
        {
            await ReplayOrRejectMismatchAsync(context, existing, requestHash);
            return;
        }

        var originalBody = context.Response.Body;
        await using var captureStream = new MemoryStream();
        context.Response.Body = captureStream;

        try
        {
            await _next(context);

            captureStream.Position = 0;
            var responseBytes = captureStream.ToArray();

            if (context.Response.StatusCode is >= 200 and < 500
                && context.Response.StatusCode != StatusCodes.Status408RequestTimeout
                && context.Response.StatusCode != StatusCodes.Status429TooManyRequests)
            {
                var record = IdempotencyRecord.Create(
                    Guid.NewGuid(),
                    userScope,
                    idempotencyKey,
                    context.Request.Method,
                    context.Request.Path.Value ?? "/",
                    requestHash,
                    context.Response.StatusCode,
                    context.Response.ContentType ?? "application/json",
                    responseBytes,
                    now,
                    now.AddHours(metadata.TtlHours));

                await store.SaveAsync(record, context.RequestAborted);
            }

            captureStream.Position = 0;
            await captureStream.CopyToAsync(originalBody, context.RequestAborted);
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    private async Task ReplayOrRejectMismatchAsync(
        HttpContext context,
        IdempotencyRecord existing,
        string requestHash)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Idempotency-Key payload mismatch on {Method} {Path} for key {IdempotencyKey}",
                context.Request.Method,
                context.Request.Path,
                existing.Key);

            await WriteProblemAsync(
                context,
                StatusCodes.Status422UnprocessableEntity,
                "idempotency_payload_mismatch",
                "The Idempotency-Key has already been used with a different request payload.");
            return;
        }

        context.Response.StatusCode = existing.StatusCode;
        context.Response.ContentType = existing.ContentType;
        context.Response.Headers[ReplayedHeader] = "true";

        if (existing.ResponseBody.Length > 0)
        {
            await context.Response.Body.WriteAsync(existing.ResponseBody, context.RequestAborted);
        }
    }

    private static string ResolveUserScope(HttpContext context, ICurrentUser currentUser)
    {
        if (currentUser.UserId is { } userId && userId != Guid.Empty)
        {
            return userId.ToString("N");
        }

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return $"anon:{ip}";
    }

    private static async Task<string> ComputeRequestHashAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        request.EnableBuffering();

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var prefix = Encoding.UTF8.GetBytes($"{request.Method.ToUpperInvariant()}:{request.Path.Value ?? "/"}:");
        sha.AppendData(prefix);

        if (request.Body.CanSeek)
        {
            request.Body.Position = 0;
        }

        var buffer = new byte[8192];
        int bytesRead;
        while ((bytesRead = await request.Body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            sha.AppendData(buffer.AsSpan(0, bytesRead));
        }

        if (request.Body.CanSeek)
        {
            request.Body.Position = 0;
        }

        return Convert.ToHexString(sha.GetHashAndReset());
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string code,
        string detail)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Detail = detail,
            Instance = context.Request.Path
        };
        problem.Extensions["code"] = code;

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(problem, context.RequestAborted);
    }
}
