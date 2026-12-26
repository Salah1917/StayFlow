using MediatR;
using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Domain;
using StayFlow.Modules.Listings.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Listings.Handlers;

public sealed class UserBannedUnpublishListingsHandler(
    ListingsDbContext db,
    PublicListingCache publicCache,
    IPublisher publisher,
    IClock clock) : INotificationHandler<UserStatusChanged>
{
    public async Task Handle(UserStatusChanged notification, CancellationToken cancellationToken)
    {
        if (notification.NewStatus != AccountStatus.Banned)
        {
            return;
        }

        var published = await db.Listings
            .Where(l => l.HostId == notification.UserId && l.Status == ListingStatus.Published)
            .ToListAsync(cancellationToken);

        if (published.Count == 0)
        {
            return;
        }

        var now = clock.UtcNow;
        var reason = string.IsNullOrWhiteSpace(notification.Reason)
            ? "Host account banned"
            : notification.Reason;

        foreach (var listing in published)
        {
            listing.Unpublish(reason, now);
            publicCache.InvalidateBySlug(listing.Slug);
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var listing in published)
        {
            await publisher.Publish(
                new ListingUnpublished(listing.Id, listing.HostId, reason, now),
                cancellationToken);
        }
    }
}

public sealed class PublicListingCacheInvalidationHandler(PublicListingCache publicCache) :
    INotificationHandler<ReviewPublished>,
    INotificationHandler<ListingPricingUpdated>,
    INotificationHandler<ListingBookingSettingsUpdated>
{
    public Task Handle(ReviewPublished notification, CancellationToken cancellationToken)
    {
        publicCache.InvalidateById(notification.ListingId);
        return Task.CompletedTask;
    }

    public Task Handle(ListingPricingUpdated notification, CancellationToken cancellationToken)
    {
        publicCache.InvalidateById(notification.ListingId);
        return Task.CompletedTask;
    }

    public Task Handle(ListingBookingSettingsUpdated notification, CancellationToken cancellationToken)
    {
        publicCache.InvalidateById(notification.ListingId);
        return Task.CompletedTask;
    }
}
