namespace StayFlow.SharedKernel.Payments;

public sealed record PayoutRequest(
    Guid HostId,
    long AmountMinorUnits,
    string Currency,
    string PayoutMethodToken,
    string IdempotencyKey);

public sealed record PayoutResult(
    bool Succeeded,
    string? ExternalTransferId,
    string? FailureReason);

/// <summary>
/// Abstraction over host payout execution (implemented by a fake provider now;
/// Stripe Connect transfers are a documented future extension).
/// </summary>
public interface IPayoutProvider
{
    Task<PayoutResult> PayoutAsync(
        PayoutRequest request,
        CancellationToken cancellationToken = default);
}

public interface IHostPayoutMethodReader
{
    Task<string?> GetPayoutMethodTokenAsync(
        Guid hostId,
        CancellationToken cancellationToken = default);
}
