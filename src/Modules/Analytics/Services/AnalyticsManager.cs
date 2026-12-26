using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Analytics.Contracts;
using StayFlow.Modules.Analytics.Data;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Time;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Analytics.Services;

public sealed class AnalyticsManager(
    AnalyticsDbContext db,
    IAnalyticsCache cache,
    IListingLookupProvider listingLookup,
    IHostResponseStatsProvider responseStatsProvider,
    IHostUpcomingCheckInsProvider upcomingCheckInsProvider,
    IClock clock,
    ILogger<AnalyticsManager> logger) : IAnalyticsApi
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    public static string HostOverviewCacheKey(Guid hostId, DateOnly from, DateOnly to) =>
        $"analytics:host:{hostId:N}:{from:yyyyMMdd}:{to:yyyyMMdd}";

    public const string AdminAnalyticsCacheKey = "analytics:admin:platform";

    public async Task<Result<HostAnalyticsOverviewResponse>> GetHostOverviewAsync(
        Guid hostId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var rangeFrom = from ?? today.AddDays(-30);
        var rangeTo = to ?? today;

        if (rangeFrom > rangeTo)
        {
            return Fail<HostAnalyticsOverviewResponse>("invalid_date_range", "'from' cannot be after 'to'.", ErrorType.Validation);
        }

        var cacheKey = HostOverviewCacheKey(hostId, rangeFrom, rangeTo);
        var cached = cache.Get<HostAnalyticsOverviewResponse>(cacheKey);
        if (cached is not null)
        {
            return Result<HostAnalyticsOverviewResponse>.Success(cached);
        }

        var hostListings = await db.ListingMetrics
            .AsNoTracking()
            .Where(l => l.HostId == hostId)
            .ToListAsync(cancellationToken);

        var daily = await db.DailyBookings
            .AsNoTracking()
            .Where(d => d.HostId == hostId && d.Date >= rangeFrom && d.Date <= rangeTo)
            .OrderBy(d => d.Date)
            .ToListAsync(cancellationToken);

        var bookingsCount = daily.Sum(d => d.ConfirmedCount);
        var bookedNights = daily.Sum(d => d.BookedNights);
        var grossRevenue = daily.Sum(d => d.GrossRevenue);
        var hostPayout = daily.Sum(d => d.HostPayout);
        var netRevenue = hostPayout > 0 ? hostPayout : Math.Max(0, grossRevenue - daily.Sum(d => d.RefundsAmount));

        var periodDays = Math.Max(1, rangeTo.DayNumber - rangeFrom.DayNumber + 1);
        var listingCount = Math.Max(1, hostListings.Count(l => l.IsActive));
        var availableNights = hostListings.Count == 0 ? 0 : listingCount * periodDays;
        var occupancyRate = availableNights == 0
            ? 0m
            : Math.Min(100m, Math.Round((decimal)bookedNights / availableNights * 100m, 2));

        var adr = bookedNights == 0 ? 0L : netRevenue / bookedNights;
        var avgStayLength = bookingsCount == 0 ? 0m : Math.Round((decimal)bookedNights / bookingsCount, 2);

        var responseRate = await responseStatsProvider.GetResponseRateAsync(hostId, cancellationToken);
        var upcoming = await upcomingCheckInsProvider.GetUpcomingCheckInsAsync(hostId, 10, cancellationToken);

        var trend = daily
            .GroupBy(d => d.Date)
            .OrderBy(g => g.Key)
            .Select(g => new DailyBookingsPoint(g.Key, g.Sum(x => x.ConfirmedCount), g.Sum(x => x.GrossRevenue)))
            .ToArray();

        var response = new HostAnalyticsOverviewResponse(
            netRevenue,
            grossRevenue,
            bookingsCount,
            bookedNights,
            occupancyRate,
            adr,
            avgStayLength,
            responseRate,
            upcoming,
            daily.FirstOrDefault()?.Currency ?? "USD",
            trend);

        cache.Set(cacheKey, response, CacheTtl);
        logger.LogInformation(
            "Computed host analytics overview for host {HostId} ({From}..{To}, bookings={BookingsCount}, revenue={Revenue})",
            hostId,
            rangeFrom,
            rangeTo,
            bookingsCount,
            netRevenue);
        return Result<HostAnalyticsOverviewResponse>.Success(response);
    }

    public async Task<Result<HostListingAnalyticsResponse>> GetListingAnalyticsAsync(
        Guid hostId,
        Guid listingId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var metric = await db.ListingMetrics.AsNoTracking().FirstOrDefaultAsync(l => l.Id == listingId, cancellationToken);
        var lookup = metric is null ? await listingLookup.GetByIdAsync(listingId, cancellationToken) : null;

        if (metric is null && lookup is null)
        {
            return Fail<HostListingAnalyticsResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        var ownerHostId = metric?.HostId ?? lookup!.HostId;
        if (ownerHostId != hostId)
        {
            logger.LogWarning("Host {HostId} denied access to analytics for listing {ListingId}", hostId, listingId);
            return Fail<HostListingAnalyticsResponse>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var rangeFrom = from ?? today.AddDays(-90);
        var rangeTo = to ?? today;
        if (rangeFrom > rangeTo)
        {
            return Fail<HostListingAnalyticsResponse>("invalid_date_range", "'from' cannot be after 'to'.", ErrorType.Validation);
        }

        var daily = await db.DailyBookings
            .AsNoTracking()
            .Where(d => d.ListingId == listingId && d.Date >= rangeFrom && d.Date <= rangeTo)
            .OrderBy(d => d.Date)
            .ToListAsync(cancellationToken);

        var bookingsCount = daily.Sum(d => d.ConfirmedCount);
        var cancelledCount = daily.Sum(d => d.CancelledCount);
        var bookedNights = daily.Sum(d => d.BookedNights);
        var grossRevenue = daily.Sum(d => d.GrossRevenue);
        var hostPayout = daily.Sum(d => d.HostPayout);
        var netRevenue = hostPayout > 0 ? hostPayout : Math.Max(0, grossRevenue - daily.Sum(d => d.RefundsAmount));

        var periodDays = Math.Max(1, rangeTo.DayNumber - rangeFrom.DayNumber + 1);
        var occupancyRate = Math.Min(100m, Math.Round((decimal)bookedNights / periodDays * 100m, 2));
        var adr = bookedNights == 0 ? 0L : netRevenue / bookedNights;
        var avgStayLength = bookingsCount == 0 ? 0m : Math.Round((decimal)bookedNights / bookingsCount, 2);
        var totalDecisions = bookingsCount + cancelledCount;
        var cancellationRate = totalDecisions == 0 ? 0m : Math.Round((decimal)cancelledCount / totalDecisions * 100m, 2);

        var byMonth = daily
            .GroupBy(d => $"{d.Date.Year:D4}-{d.Date.Month:D2}")
            .OrderBy(g => g.Key)
            .Select(g => new MonthlyRevenuePoint(
                g.Key,
                g.Sum(x => x.HostPayout > 0 ? x.HostPayout : Math.Max(0, x.GrossRevenue - x.RefundsAmount)),
                g.Sum(x => x.ConfirmedCount)))
            .ToArray();

        return Result<HostListingAnalyticsResponse>.Success(new HostListingAnalyticsResponse(
            listingId,
            netRevenue,
            grossRevenue,
            bookingsCount,
            bookedNights,
            occupancyRate,
            adr,
            avgStayLength,
            cancellationRate,
            metric?.Currency ?? "USD",
            byMonth));
    }

    public async Task<Result<AdminPlatformAnalyticsResponse>> GetAdminAnalyticsAsync(
        CancellationToken cancellationToken = default)
    {
        var cached = cache.Get<AdminPlatformAnalyticsResponse>(AdminAnalyticsCacheKey);
        if (cached is not null)
        {
            return Result<AdminPlatformAnalyticsResponse>.Success(cached);
        }

        var metrics = await db.ListingMetrics.AsNoTracking().ToListAsync(cancellationToken);
        var daily = await db.DailyBookings.AsNoTracking().ToListAsync(cancellationToken);

        var gmv = metrics.Sum(m => m.GrossRevenue);
        var totalRefunds = metrics.Sum(m => m.RefundsAmount);
        var hostPayouts = metrics.Sum(m => m.HostPayout);
        // Platform revenue is net GMV minus host payouts (or ~15% when escrow hasn't released yet)
        var platformRevenue = hostPayouts > 0
            ? Math.Max(0, gmv - totalRefunds - hostPayouts)
            : (long)Math.Round(Math.Max(0, gmv - totalRefunds) * 0.15m);

        var activeListings = metrics.Count(m => m.IsActive);
        var totalBookings = metrics.Sum(m => m.ConfirmedBookings);
        var totalCancelled = metrics.Sum(m => m.CancelledBookings);
        var decisions = totalBookings + totalCancelled;
        var cancellationRate = decisions == 0 ? 0m : Math.Round((decimal)totalCancelled / decisions * 100m, 2);

        var bookingsPerDay = daily
            .GroupBy(d => d.Date)
            .OrderBy(g => g.Key)
            .Select(g => new DailyBookingsPoint(g.Key, g.Sum(x => x.ConfirmedCount), g.Sum(x => x.GrossRevenue)))
            .ToArray();

        var topCities = metrics
            .Where(m => !string.IsNullOrWhiteSpace(m.City))
            .GroupBy(m => m.City, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TopCityStat(g.Key, g.Sum(x => x.ConfirmedBookings), g.Sum(x => x.GrossRevenue)))
            .OrderByDescending(c => c.Gmv)
            .ThenByDescending(c => c.BookingsCount)
            .Take(10)
            .ToArray();

        var response = new AdminPlatformAnalyticsResponse(
            gmv,
            platformRevenue,
            activeListings,
            totalBookings,
            cancellationRate,
            metrics.FirstOrDefault()?.Currency ?? "USD",
            bookingsPerDay,
            topCities);

        cache.Set(AdminAnalyticsCacheKey, response, CacheTtl);
        logger.LogInformation(
            "Computed admin platform analytics (gmv={Gmv}, active_listings={ActiveListings}, total_bookings={TotalBookings})",
            gmv,
            activeListings,
            totalBookings);
        return Result<AdminPlatformAnalyticsResponse>.Success(response);
    }

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
