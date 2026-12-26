using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Domain;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Listings.Services;

public sealed class ListingsLookupProvider(IListingsRepository repository) : IListingLookupProvider
{
    public async Task<ListingLookupDto?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: false, cancellationToken);
        return listing is null ? null : Map(listing);
    }

    public async Task<ListingLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindBySlugAsync(slug, includeAmenities: false, cancellationToken);
        return listing is null ? null : Map(listing);
    }

    public async Task<ListingAccessDetailsDto?> GetAccessDetailsAsync(Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: false, cancellationToken);
        if (listing is null)
        {
            return null;
        }

        return new ListingAccessDetailsDto(
            listing.Id,
            listing.Title,
            listing.Address.Line1,
            listing.Address.City,
            listing.Address.Region,
            listing.Address.Country,
            listing.Address.PostalCode,
            listing.Latitude,
            listing.Longitude,
            listing.HouseRules.QuietHours,
            listing.HouseRules.Smoking,
            listing.HouseRules.Pets,
            listing.HouseRules.Parties);
    }

    private static ListingLookupDto Map(Listing listing) => new(
        listing.Id,
        listing.HostId,
        listing.Title,
        listing.Slug,
        listing.TimeZone,
        listing.Status == ListingStatus.Published,
        listing.CancellationPolicy,
        listing.MaxGuests);
}

/// <summary>
/// Real implementation of Phase 2's <see cref="IListingMediaGuard"/> seam.
/// </summary>
public sealed class ListingsMediaGuard(IListingsRepository repository) : IListingMediaGuard
{
    public async Task<ListingMediaStatus> GetStatusAsync(
        Guid listingId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: false, cancellationToken);
        if (listing is null)
        {
            return new ListingMediaStatus(Exists: false, IsOwner: false, IsPublished: false);
        }

        return new ListingMediaStatus(
            Exists: true,
            IsOwner: listing.HostId == userId,
            IsPublished: listing.Status == ListingStatus.Published);
    }
}

/// <summary>
/// Real implementation of Phase 2's <see cref="IHostListingsProvider"/> seam for Users' public host profile.
/// </summary>
public sealed class ListingsHostListingsProvider(
    IListingsRepository repository,
    IListingPhotosProvider photosProvider,
    IListingBookingInfoProvider bookingInfoProvider,
    IListingRatingsProvider ratingsProvider) : IHostListingsProvider
{
    public async Task<HostListingAggregates> GetHostListingsAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var published = await repository.GetPublishedByHostAsync(hostId, cancellationToken);
        if (published.Count == 0)
        {
            return new HostListingAggregates(0, 0, 0m, []);
        }

        var summaries = new List<HostPublicListingSummary>(published.Count);
        var totalReviews = 0;
        var weightedRatingSum = 0m;

        foreach (var listing in published)
        {
            var photos = await photosProvider.GetPhotosAsync(listing.Id, cancellationToken);
            var cover = photos.FirstOrDefault(p => p.IsCover) ?? photos.FirstOrDefault();
            var pricing = await bookingInfoProvider.GetPricingAsync(listing.Id, cancellationToken);
            var ratings = await ratingsProvider.GetRatingSummaryAsync(listing.Id, cancellationToken);

            totalReviews += ratings.ReviewCount;
            weightedRatingSum += ratings.AvgRating * ratings.ReviewCount;

            summaries.Add(new HostPublicListingSummary(
                listing.Id,
                listing.Title,
                listing.Slug,
                cover?.MediumUrl ?? cover?.OriginalUrl,
                pricing?.BasePrice ?? 0,
                pricing?.Currency ?? "USD",
                ratings.AvgRating,
                ratings.ReviewCount));
        }

        var avgRating = totalReviews == 0 ? 0m : Math.Round(weightedRatingSum / totalReviews, 2);
        return new HostListingAggregates(published.Count, totalReviews, avgRating, summaries);
    }
}
