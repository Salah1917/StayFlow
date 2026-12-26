using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Analytics.Data;
using StayFlow.Modules.Analytics.Domain;
using StayFlow.Modules.Analytics.Services;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Analytics.Handlers;

public sealed class AnalyticsProjectionHandlers(
    AnalyticsDbContext db,
    IListingLookupProvider listingLookup,
    IAnalyticsCache cache,
    ILogger<AnalyticsProjectionHandlers> logger) :
    INotificationHandler<ListingPublished>,
    INotificationHandler<ListingUnpublished>,
    INotificationHandler<BookingConfirmed>,
    INotificationHandler<BookingCancelled>,
    INotificationHandler<BookingCompleted>,
    INotificationHandler<EscrowReleased>
{
    public async Task Handle(ListingPublished notification, CancellationToken cancellationToken)
    {
        var access = await listingLookup.GetAccessDetailsAsync(notification.ListingId, cancellationToken);
        var city = access?.City ?? string.Empty;

        var metric = await db.ListingMetrics.FirstOrDefaultAsync(l => l.Id == notification.ListingId, cancellationToken);
        if (metric is null)
        {
            metric = ListingAnalyticsMetric.Create(
                notification.ListingId,
                notification.HostId,
                notification.Title,
                city,
                isActive: true,
                "USD",
                notification.OccurredAt);
            await db.ListingMetrics.AddAsync(metric, cancellationToken);
        }
        else
        {
            metric.SetActive(true, notification.Title, city, notification.OccurredAt);
        }

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(AnalyticsManager.AdminAnalyticsCacheKey);
        logger.LogInformation(
            "Projected ListingPublished for listing {ListingId} (host={HostId})",
            notification.ListingId,
            notification.HostId);
    }

    public async Task Handle(ListingUnpublished notification, CancellationToken cancellationToken)
    {
        var metric = await db.ListingMetrics.FirstOrDefaultAsync(l => l.Id == notification.ListingId, cancellationToken);
        if (metric is not null)
        {
            metric.SetActive(false, null, null, notification.OccurredAt);
            await db.SaveChangesAsync(cancellationToken);
            cache.Remove(AnalyticsManager.AdminAnalyticsCacheKey);
            logger.LogInformation("Projected ListingUnpublished for listing {ListingId}", notification.ListingId);
        }
    }

    public async Task Handle(BookingConfirmed notification, CancellationToken cancellationToken)
    {
        if (await db.BookingProjections.AnyAsync(b => b.Id == notification.BookingId, cancellationToken))
        {
            logger.LogDebug("Skipped duplicate BookingConfirmed projection for booking {BookingId}", notification.BookingId);
            return;
        }

        var access = await listingLookup.GetAccessDetailsAsync(notification.ListingId, cancellationToken);
        var city = access?.City ?? string.Empty;
        var nights = Math.Max(0, notification.CheckOut.DayNumber - notification.CheckIn.DayNumber);
        var dateKey = DateOnly.FromDateTime(notification.OccurredAt.UtcDateTime);

        var projection = BookingProjectionRecord.Create(
            notification.BookingId,
            notification.ListingId,
            notification.HostId,
            city,
            notification.CheckIn,
            notification.CheckOut,
            notification.TotalAmount,
            notification.Currency,
            notification.OccurredAt);
        await db.BookingProjections.AddAsync(projection, cancellationToken);

        var listingMetric = await EnsureListingMetricAsync(
            notification.ListingId, notification.HostId, notification.ListingTitle, city, notification.Currency, notification.OccurredAt, cancellationToken);
        listingMetric.RecordConfirmed(nights, notification.TotalAmount, notification.OccurredAt);

        var daily = await EnsureDailyAsync(
            dateKey, notification.ListingId, notification.HostId, city, notification.Currency, notification.OccurredAt, cancellationToken);
        daily.RecordConfirmed(nights, notification.TotalAmount, notification.OccurredAt);

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(AnalyticsManager.AdminAnalyticsCacheKey);
        logger.LogInformation(
            "Projected BookingConfirmed for booking {BookingId} (listing={ListingId}, nights={Nights}, gross={GrossAmount} {Currency})",
            notification.BookingId,
            notification.ListingId,
            nights,
            notification.TotalAmount,
            notification.Currency);
    }

    public async Task Handle(BookingCancelled notification, CancellationToken cancellationToken)
    {
        var projection = await db.BookingProjections.FirstOrDefaultAsync(b => b.Id == notification.BookingId, cancellationToken);
        if (projection is null || projection.IsCancelled)
        {
            return;
        }

        projection.MarkCancelled();
        var dateKey = DateOnly.FromDateTime(notification.OccurredAt.UtcDateTime);

        var listingMetric = await db.ListingMetrics.FirstOrDefaultAsync(l => l.Id == notification.ListingId, cancellationToken);
        listingMetric?.RecordCancelled(projection.Nights, notification.RefundAmount, notification.OccurredAt);

        var daily = await EnsureDailyAsync(
            dateKey, notification.ListingId, notification.HostId, projection.City, notification.Currency, notification.OccurredAt, cancellationToken);
        daily.RecordCancelled(projection.Nights, notification.RefundAmount, notification.OccurredAt);

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(AnalyticsManager.AdminAnalyticsCacheKey);
        logger.LogInformation(
            "Projected BookingCancelled for booking {BookingId} (listing={ListingId}, refund={RefundAmount} {Currency})",
            notification.BookingId,
            notification.ListingId,
            notification.RefundAmount,
            notification.Currency);
    }

    public async Task Handle(BookingCompleted notification, CancellationToken cancellationToken)
    {
        var projection = await db.BookingProjections.FirstOrDefaultAsync(b => b.Id == notification.BookingId, cancellationToken);
        if (projection is null || projection.IsCompleted)
        {
            return;
        }

        projection.MarkCompleted();
        var dateKey = DateOnly.FromDateTime(notification.OccurredAt.UtcDateTime);

        var listingMetric = await db.ListingMetrics.FirstOrDefaultAsync(l => l.Id == notification.ListingId, cancellationToken);
        listingMetric?.RecordCompleted(notification.OccurredAt);

        var daily = await EnsureDailyAsync(
            dateKey, notification.ListingId, notification.HostId, projection.City, projection.Currency, notification.OccurredAt, cancellationToken);
        daily.RecordCompleted(notification.OccurredAt);

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(AnalyticsManager.AdminAnalyticsCacheKey);
        logger.LogInformation(
            "Projected BookingCompleted for booking {BookingId} (listing={ListingId})",
            notification.BookingId,
            notification.ListingId);
    }

    public async Task Handle(EscrowReleased notification, CancellationToken cancellationToken)
    {
        var projection = await db.BookingProjections.FirstOrDefaultAsync(b => b.Id == notification.BookingId, cancellationToken);
        if (projection is null || projection.EscrowReleasedRecorded)
        {
            return;
        }

        projection.MarkEscrowReleased();
        var dateKey = DateOnly.FromDateTime(notification.OccurredAt.UtcDateTime);

        var listingMetric = await db.ListingMetrics.FirstOrDefaultAsync(l => l.Id == projection.ListingId, cancellationToken);
        listingMetric?.RecordEscrowReleased(notification.HostPayoutAmount, notification.OccurredAt);

        var daily = await EnsureDailyAsync(
            dateKey, projection.ListingId, projection.HostId, projection.City, projection.Currency, notification.OccurredAt, cancellationToken);
        daily.RecordEscrowReleased(notification.HostPayoutAmount, notification.OccurredAt);

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(AnalyticsManager.AdminAnalyticsCacheKey);
        logger.LogInformation(
            "Projected EscrowReleased for booking {BookingId} (payment={PaymentId}, host_payout={HostPayoutAmount} {Currency})",
            notification.BookingId,
            notification.PaymentId,
            notification.HostPayoutAmount,
            notification.Currency);
    }

    private async Task<ListingAnalyticsMetric> EnsureListingMetricAsync(
        Guid listingId,
        Guid hostId,
        string title,
        string city,
        string currency,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var metric = await db.ListingMetrics.FirstOrDefaultAsync(l => l.Id == listingId, cancellationToken);
        if (metric is not null)
        {
            return metric;
        }

        metric = ListingAnalyticsMetric.Create(listingId, hostId, title, city, isActive: true, currency, now);
        await db.ListingMetrics.AddAsync(metric, cancellationToken);
        return metric;
    }

    private async Task<DailyBookingMetric> EnsureDailyAsync(
        DateOnly date,
        Guid listingId,
        Guid hostId,
        string city,
        string currency,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var daily = await db.DailyBookings.FirstOrDefaultAsync(d => d.Date == date && d.ListingId == listingId, cancellationToken);
        if (daily is not null)
        {
            return daily;
        }

        daily = DailyBookingMetric.Create(date, listingId, hostId, city, currency, now);
        await db.DailyBookings.AddAsync(daily, cancellationToken);
        return daily;
    }
}
