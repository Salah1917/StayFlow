using Microsoft.Extensions.Logging;
using StayFlow.SharedKernel.Payments;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Users.Services;

/// <summary>
/// Default read stub until the Listings module replaces it in Phase 3.
/// </summary>
public sealed class NullHostListingsProvider : IHostListingsProvider
{
    public Task<HostListingAggregates> GetHostListingsAsync(
        Guid hostId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new HostListingAggregates(0, 0, 0m, []));
}

/// <summary>
/// Default read stub until the Messaging module replaces it in Phase 6.
/// </summary>
public sealed class NullHostResponseStatsProvider : IHostResponseStatsProvider
{
    public Task<decimal?> GetResponseRateAsync(
        Guid hostId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<decimal?>(null);
}

/// <summary>
/// Fake payout provider for local development and tests. Stripe Connect transfers
/// are a documented future extension.
/// </summary>
public sealed class FakePayoutProvider(ILogger<FakePayoutProvider> logger) : IPayoutProvider
{
    public Task<PayoutResult> PayoutAsync(
        PayoutRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.PayoutMethodToken))
        {
            return Task.FromResult(new PayoutResult(false, null, "missing_payout_method"));
        }

        var transferId = $"fake_po_{Guid.NewGuid():N}"[..24];
        logger.LogInformation(
            "Executed simulated payout {TransferId} for host {HostId} amount {Amount} {Currency}",
            transferId,
            request.HostId,
            request.AmountMinorUnits,
            request.Currency);

        return Task.FromResult(new PayoutResult(true, transferId, null));
    }
}
