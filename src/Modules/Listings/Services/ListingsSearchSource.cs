using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Search;

namespace StayFlow.Modules.Listings.Services;

public sealed class ListingsSearchSource(
    ListingsDbContext db,
    IListingPhotosProvider photosProvider,
    IListingBookingInfoProvider bookingInfoProvider,
    IListingRatingsProvider ratingsProvider) : IListingSearchSource
{
    public async Task<PagedResult<ListingSearchDocument>> GetPublishedBatchAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);

        var query = db.Listings
            .AsNoTracking()
            .Include(l => l.Amenities)
            .Where(l => l.Status == ListingStatus.Published);

        var total = await query.CountAsync(cancellationToken);
        var listings = await query
            .OrderBy(l => l.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var docs = new List<ListingSearchDocument>(listings.Count);
        foreach (var listing in listings)
        {
            docs.Add(await BuildDocumentAsync(listing, cancellationToken));
        }

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return new PagedResult<ListingSearchDocument>(docs, page, pageSize, total, totalPages);
    }

    public async Task<ListingSearchDocument?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await db.Listings
            .AsNoTracking()
            .Include(l => l.Amenities)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.Status == ListingStatus.Published, cancellationToken);

        return listing is null ? null : await BuildDocumentAsync(listing, cancellationToken);
    }

    private async Task<ListingSearchDocument> BuildDocumentAsync(Listing listing, CancellationToken cancellationToken)
    {
        var photos = await photosProvider.GetPhotosAsync(listing.Id, cancellationToken);
        var cover = photos.FirstOrDefault(p => p.IsCover) ?? photos.FirstOrDefault();
        var pricing = await bookingInfoProvider.GetPricingAsync(listing.Id, cancellationToken);
        var settings = await bookingInfoProvider.GetBookingSettingsAsync(listing.Id, cancellationToken);
        var ratings = await ratingsProvider.GetRatingSummaryAsync(listing.Id, cancellationToken);

        return new ListingSearchDocument(
            listing.Id,
            listing.Title,
            listing.Slug,
            listing.Latitude,
            listing.Longitude,
            listing.PropertyType,
            listing.RoomType,
            listing.MaxGuests,
            listing.Bedrooms,
            pricing?.BasePrice ?? 0,
            pricing?.Currency ?? "USD",
            ratings.AvgRating,
            ratings.ReviewCount,
            listing.Amenities.Select(a => a.AmenityId).OrderBy(id => id).ToArray(),
            cover?.MediumUrl ?? cover?.OriginalUrl,
            settings?.InstantBook ?? true,
            listing.UpdatedAt);
    }
}
