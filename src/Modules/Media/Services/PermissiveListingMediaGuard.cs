using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Media.Services;

/// <summary>
/// Default guard until the Listings module provides the real ownership &amp; publish-state guard in Phase 3.
/// </summary>
public sealed class PermissiveListingMediaGuard : IListingMediaGuard
{
    public Task<ListingMediaStatus> GetStatusAsync(
        Guid listingId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ListingMediaStatus(Exists: true, IsOwner: true, IsPublished: false));
}
