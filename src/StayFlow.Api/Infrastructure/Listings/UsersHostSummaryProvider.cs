using StayFlow.Modules.Users;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Api.Infrastructure.Listings;

/// <summary>
/// Bridges Listings' <see cref="IHostSummaryProvider"/> seam to Users' <see cref="IUsersApi"/>.
/// </summary>
public sealed class UsersHostSummaryProvider(IUsersApi users) : IHostSummaryProvider
{
    public async Task<ListingHostSummary?> GetHostSummaryAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var hostResult = await users.GetHostAsync(hostId, cancellationToken);
        if (!hostResult.IsSuccess)
        {
            return null;
        }

        var hasPayout = await users.HasHostPayoutMethodAsync(hostId, cancellationToken);
        var host = hostResult.Value;

        return new ListingHostSummary(
            host.Id,
            host.FirstName,
            host.AvatarUrl,
            host.JoinedAt,
            host.IsVerified,
            host.ResponseTimeHint,
            host.ResponseRate,
            hasPayout);
    }
}
