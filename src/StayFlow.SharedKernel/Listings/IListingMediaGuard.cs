namespace StayFlow.SharedKernel.Listings;

public sealed record ListingMediaStatus(
    bool Exists,
    bool IsOwner,
    bool IsPublished);

/// <summary>
/// Cross-module guard implemented by Listings (or a permissive stub until Listings
/// lands) so Media enforces ownership and the 5-photo minimum on published listings.
/// </summary>
public interface IListingMediaGuard
{
    Task<ListingMediaStatus> GetStatusAsync(
        Guid listingId,
        Guid userId,
        CancellationToken cancellationToken = default);
}
