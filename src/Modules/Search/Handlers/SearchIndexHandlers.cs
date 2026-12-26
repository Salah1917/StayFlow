using MediatR;
using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Search.Data;
using StayFlow.Modules.Search.Services;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Search;

namespace StayFlow.Modules.Search.Handlers;

public sealed class SearchIndexSyncHandlers(
    SearchDbContext db,
    SearchManager searchManager,
    IListingSearchSource listingSource,
    IListingRatingsProvider ratingsProvider) :
    INotificationHandler<ListingPublished>,
    INotificationHandler<ListingUpdated>,
    INotificationHandler<ListingUnpublished>,
    INotificationHandler<ReviewPublished>,
    INotificationHandler<ListingPricingUpdated>,
    INotificationHandler<ListingBookingSettingsUpdated>
{
    public async Task Handle(ListingPublished notification, CancellationToken cancellationToken)
    {
        var doc = await listingSource.GetByIdAsync(notification.ListingId, cancellationToken);
        if (doc is not null)
        {
            await searchManager.UpsertDocumentAsync(doc, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task Handle(ListingUpdated notification, CancellationToken cancellationToken)
    {
        var doc = await listingSource.GetByIdAsync(notification.ListingId, cancellationToken);
        if (doc is not null)
        {
            await searchManager.UpsertDocumentAsync(doc, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task Handle(ListingUnpublished notification, CancellationToken cancellationToken)
    {
        var entry = await db.ListingIndex.FirstOrDefaultAsync(x => x.ListingId == notification.ListingId, cancellationToken);
        if (entry is not null)
        {
            db.ListingIndex.Remove(entry);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task Handle(ReviewPublished notification, CancellationToken cancellationToken)
    {
        var entry = await db.ListingIndex.FirstOrDefaultAsync(x => x.ListingId == notification.ListingId, cancellationToken);
        if (entry is null)
        {
            return;
        }

        var summary = await ratingsProvider.GetRatingSummaryAsync(notification.ListingId, cancellationToken);
        entry.AvgRating = summary.AvgRating;
        entry.RatingCount = summary.ReviewCount;
        entry.UpdatedAt = notification.OccurredAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task Handle(ListingPricingUpdated notification, CancellationToken cancellationToken)
    {
        var entry = await db.ListingIndex.FirstOrDefaultAsync(x => x.ListingId == notification.ListingId, cancellationToken);
        if (entry is null)
        {
            return;
        }

        entry.BasePrice = notification.BasePrice;
        entry.Currency = notification.Currency;
        entry.UpdatedAt = notification.OccurredAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task Handle(ListingBookingSettingsUpdated notification, CancellationToken cancellationToken)
    {
        var entry = await db.ListingIndex.FirstOrDefaultAsync(x => x.ListingId == notification.ListingId, cancellationToken);
        if (entry is null)
        {
            return;
        }

        entry.InstantBook = notification.InstantBook;
        entry.UpdatedAt = notification.OccurredAt;
        await db.SaveChangesAsync(cancellationToken);
    }
}
