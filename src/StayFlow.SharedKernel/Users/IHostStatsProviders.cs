namespace StayFlow.SharedKernel.Users;

public sealed record HostPublicListingSummary(
    Guid Id,
    string Title,
    string Slug,
    string? CoverPhotoUrl,
    long BasePrice,
    string Currency,
    decimal AvgRating,
    int ReviewCount);

public sealed record HostListingAggregates(
    int ListingCount,
    int ReviewCount,
    decimal AvgRating,
    IReadOnlyList<HostPublicListingSummary> PublishedListings);

/// <summary>
/// Read seam implemented by Listings (or a default stub until Listings lands)
/// so Users can populate <c>GET /api/hosts/{id}</c> without referencing Listings.
/// </summary>
public interface IHostListingsProvider
{
    Task<HostListingAggregates> GetHostListingsAsync(
        Guid hostId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read seam implemented by Messaging (or a default stub until Messaging lands)
/// for host response rate on public host profiles.
/// </summary>
public interface IHostResponseStatsProvider
{
    Task<decimal?> GetResponseRateAsync(
        Guid hostId,
        CancellationToken cancellationToken = default);
}
