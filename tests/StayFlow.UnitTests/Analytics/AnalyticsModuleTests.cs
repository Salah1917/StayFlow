using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Modules.Analytics.Data;
using StayFlow.Modules.Analytics.Handlers;
using StayFlow.Modules.Analytics.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Time;
using StayFlow.SharedKernel.Users;

namespace StayFlow.UnitTests.Analytics;

public sealed class AnalyticsModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Event_projections_compute_host_overview_occupancy_adr_listing_and_admin_stats()
    {
        var hostId = Guid.NewGuid();
        var otherHostId = Guid.NewGuid();
        var listingId = Guid.NewGuid();
        var booking1 = Guid.NewGuid();
        var booking2 = Guid.NewGuid();

        var listingLookup = Substitute.For<IListingLookupProvider>();
        listingLookup.GetAccessDetailsAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingAccessDetailsDto(listingId, "Nile Loft", "1 Nile", "Cairo", "Cairo", "EG", "11511", 30.04, 31.23, "", false, false, false));

        var responseStats = Substitute.For<IHostResponseStatsProvider>();
        responseStats.GetResponseRateAsync(hostId, Arg.Any<CancellationToken>()).Returns(95.0m);

        var upcoming = Substitute.For<IHostUpcomingCheckInsProvider>();
        upcoming.GetUpcomingCheckInsAsync(hostId, 10, Arg.Any<CancellationToken>())
            .Returns([new UpcomingCheckInSummary(booking1, listingId, Guid.NewGuid(), new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 10), "CONF12345678")]);

        var (manager, db, cache) = CreateManager(listingLookup, responseStats, upcoming);
        var projector = new AnalyticsProjectionHandlers(db, listingLookup, cache, NullLogger<AnalyticsProjectionHandlers>.Instance);

        await projector.Handle(new ListingPublished(listingId, hostId, "Nile Loft", "nile-loft", BaseNow), CancellationToken.None);

        // Booking 1: 5 nights, 50,000 gross, 44,000 host payout
        await projector.Handle(new BookingConfirmed(
            booking1, listingId, Guid.NewGuid(), hostId, "Nile Loft",
            new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 10), 50000, "USD", "CONF12345678", BaseNow), CancellationToken.None);
        await projector.Handle(new EscrowReleased(Guid.NewGuid(), booking1, hostId, 44000, "USD", BaseNow), CancellationToken.None);
        await projector.Handle(new BookingCompleted(booking1, listingId, Guid.NewGuid(), hostId, BaseNow), CancellationToken.None);

        // Booking 2: 3 nights confirmed then cancelled with 15,000 refund
        await projector.Handle(new BookingConfirmed(
            booking2, listingId, Guid.NewGuid(), hostId, "Nile Loft",
            new DateOnly(2027, 1, 12), new DateOnly(2027, 1, 15), 30000, "USD", "CONF87654321", BaseNow), CancellationToken.None);
        await projector.Handle(new BookingCancelled(
            booking2, listingId, Guid.NewGuid(), hostId, "guest", 15000, "USD", "plans", BaseNow), CancellationToken.None);

        // Idempotent duplicate BookingConfirmed ignored
        await projector.Handle(new BookingConfirmed(
            booking1, listingId, Guid.NewGuid(), hostId, "Nile Loft",
            new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 10), 50000, "USD", "CONF12345678", BaseNow), CancellationToken.None);

        var from = new DateOnly(2026, 12, 20);
        var to = new DateOnly(2026, 12, 29); // 10-day window -> 5 booked nights = 50% occupancy
        var overview = await manager.GetHostOverviewAsync(hostId, from, to);

        Assert.True(overview.IsSuccess);
        Assert.Equal(44000L, overview.Value.Revenue);
        Assert.Equal(80000L, overview.Value.GrossRevenue);
        Assert.Equal(2, overview.Value.BookingsCount);
        Assert.Equal(5, overview.Value.BookedNights);
        Assert.Equal(50.0m, overview.Value.OccupancyRate);
        Assert.Equal(8800L, overview.Value.AverageDailyRate);
        Assert.Equal(95.0m, overview.Value.ResponseRate);
        Assert.Single(overview.Value.UpcomingCheckIns);

        // Other host gets 403 on listing analytics
        var forbidden = await manager.GetListingAnalyticsAsync(otherHostId, listingId, from, to);
        Assert.False(forbidden.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, forbidden.Error!.Type);

        var listingAnalytics = await manager.GetListingAnalyticsAsync(hostId, listingId, from, to);
        Assert.True(listingAnalytics.IsSuccess);
        Assert.Equal(33.33m, listingAnalytics.Value.CancellationRate); // 1 cancelled / 3 decisions (2 conf + 1 canc)

        // Admin platform stats
        var admin = await manager.GetAdminAnalyticsAsync();
        Assert.True(admin.IsSuccess);
        Assert.Equal(80000L, admin.Value.Gmv);
        Assert.Equal(21000L, admin.Value.PlatformRevenue); // 80000 - 15000 - 44000
        Assert.Equal(1, admin.Value.ActiveListings);
        var topCity = Assert.Single(admin.Value.TopCities);
        Assert.Equal("Cairo", topCity.City);
    }

    private static (AnalyticsManager Manager, AnalyticsDbContext Db, IAnalyticsCache Cache) CreateManager(
        IListingLookupProvider listingLookup,
        IHostResponseStatsProvider responseStats,
        IHostUpcomingCheckInsProvider upcoming)
    {
        var options = new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseInMemoryDatabase($"AnalyticsUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new AnalyticsDbContext(options);
        var cache = new MemoryAnalyticsCache(new MemoryCache(new MemoryCacheOptions()));
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var manager = new AnalyticsManager(
            db,
            cache,
            listingLookup,
            responseStats,
            upcoming,
            clock,
            NullLogger<AnalyticsManager>.Instance);

        return (manager, db, cache);
    }
}
