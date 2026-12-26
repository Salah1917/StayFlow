namespace StayFlow.SharedKernel.Idempotency;

/// <summary>
/// Marks an HTTP endpoint as requiring an <c>Idempotency-Key</c> header.
/// Enforced by <c>IdempotencyMiddleware</c> in <c>StayFlow.Api</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class RequiresIdempotencyAttribute : Attribute
{
    public RequiresIdempotencyAttribute(int ttlHours = 24)
    {
        if (ttlHours <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ttlHours), "TTL hours must be positive.");
        }

        TtlHours = ttlHours;
    }

    public int TtlHours { get; }
}
