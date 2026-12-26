using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Reviews.Data;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Reviews;

namespace StayFlow.Modules.Reviews.Services;

public sealed class ReviewsListingRatingsProvider(ReviewsDbContext db) : IListingRatingsProvider
{
    public async Task<ListingRatingSummary> GetRatingSummaryAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var agg = await db.ListingAggregates
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == listingId, cancellationToken);

        return agg is null
            ? new ListingRatingSummary(0m, 0, 0m, 0m, 0m, 0m, 0m, 0m)
            : new ListingRatingSummary(
                agg.AvgRating,
                agg.ReviewCount,
                agg.AvgCleanliness,
                agg.AvgAccuracy,
                agg.AvgCommunication,
                agg.AvgLocation,
                agg.AvgCheckIn,
                agg.AvgValue);
    }
}

public sealed class NullBookingReviewSeam : IBookingReviewSeam
{
    public Task<BookingReviewContext?> GetForReviewAsync(Guid bookingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<BookingReviewContext?>(null);
}
