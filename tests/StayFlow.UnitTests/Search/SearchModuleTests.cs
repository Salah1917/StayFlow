using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Modules.Search.Contracts;
using StayFlow.Modules.Search.Data;
using StayFlow.Modules.Search.Domain;
using StayFlow.Modules.Search.Handlers;
using StayFlow.Modules.Search.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Search;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Search;

public sealed class SearchModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SearchListings_validates_spatial_caps_and_rejects_both_radius_and_viewport()
    {
        var (manager, _, _, _) = CreateManager();

        var both = await manager.SearchListingsAsync(new SearchListingsQuery(
            30.04, 31.23, 10, 29.9, 31.1, 30.2, 31.4,
            null, null, null, null, null, null, null, null, null, null, null, null, null));
        Assert.False(both.IsSuccess);
        Assert.Equal("ambiguous_spatial_filter", both.Error!.Code);

        var tooFar = await manager.SearchListingsAsync(new SearchListingsQuery(
            30.04, 31.23, 250, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null));
        Assert.False(tooFar.IsSuccess);
        Assert.Equal("radius_out_of_bounds", tooFar.Error!.Code);

        var hugeBox = await manager.SearchListingsAsync(new SearchListingsQuery(
            null, null, null, 10.0, 10.0, 25.0, 25.0,
            null, null, null, null, null, null, null, null, null, null, null, null, null));
        Assert.False(hugeBox.IsSuccess);
        Assert.Equal("viewport_too_large", hugeBox.Error!.Code);
    }

    [Fact]
    public async Task Radius_search_filters_amenities_dates_sorts_and_paginates_with_keyset_cursor()
    {
        var availability = Substitute.For<IBookingAvailabilitySeam>();
        var metrics = Substitute.For<ISearchMetrics>();
        var (manager, db, _, _) = CreateManager(availability: availability, metrics: metrics);

        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();
        var idUnavailable = Guid.NewGuid();
        var idTooFar = Guid.NewGuid();

        db.ListingIndex.AddRange(
            ListingIndexEntry.Create(id1, "Budget Loft", "budget-loft", 30.0444, 31.2357, "apartment", "entire_place", 4, 1, 5000, "USD", 4.7m, 10, [1, 5, 9], null, true, BaseNow),
            ListingIndexEntry.Create(id2, "Mid Flat", "mid-flat", 30.0500, 31.2400, "apartment", "entire_place", 4, 2, 8000, "USD", 4.9m, 20, [1, 5, 9, 11], null, true, BaseNow),
            ListingIndexEntry.Create(id3, "Luxury Penthouse", "lux-pent", 30.0550, 31.2450, "apartment", "entire_place", 6, 3, 15000, "USD", 5.0m, 5, [1, 5, 9], null, true, BaseNow),
            ListingIndexEntry.Create(idUnavailable, "Booked Loft", "booked-loft", 30.0450, 31.2360, "apartment", "entire_place", 4, 2, 6000, "USD", 4.8m, 8, [1, 5, 9], null, true, BaseNow),
            ListingIndexEntry.Create(idTooFar, "Alexandria Villa", "alex-villa", 31.2001, 29.9187, "villa", "entire_place", 6, 3, 7000, "USD", 4.9m, 12, [1, 5, 9], null, true, BaseNow));
        await db.SaveChangesAsync();

        var checkIn = new DateOnly(2027, 2, 1);
        var checkOut = new DateOnly(2027, 2, 4);

        availability.GetUnavailableListingIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), checkIn, checkOut, Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { idUnavailable });
        availability.CalculateTotalPricesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), checkIn, checkOut, Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>().ToDictionary(id => id, _ => 25000L));

        // Page 1 (limit=2, sort=price_asc, amenities=1,5,9)
        var page1 = await manager.SearchListingsAsync(new SearchListingsQuery(
            30.0444, 31.2357, 20, null, null, null, null,
            checkIn, checkOut, 2, null, null, null, null, "1,5,9", null, null, null,
            "price_asc", null, Limit: 2));

        Assert.True(page1.IsSuccess);
        Assert.Equal(3, page1.Value.Meta.TotalEstimate);
        Assert.NotNull(page1.Value.Meta.NextCursor);
        Assert.Equal([id1, id2], page1.Value.Data.Select(d => d.Id).ToArray());
        Assert.All(page1.Value.Data, d => Assert.Equal(25000L, d.TotalPrice));
        metrics.Received(1).RecordSearchDuration(Arg.Any<double>());

        // Page 2 using next_cursor
        var page2 = await manager.SearchListingsAsync(new SearchListingsQuery(
            30.0444, 31.2357, 20, null, null, null, null,
            checkIn, checkOut, 2, null, null, null, null, "1,5,9", null, null, null,
            "price_asc", page1.Value.Meta.NextCursor, Limit: 2));

        Assert.True(page2.IsSuccess);
        Assert.Null(page2.Value.Meta.NextCursor);
        var single = Assert.Single(page2.Value.Data);
        Assert.Equal(id3, single.Id);
    }

    [Fact]
    public async Task Places_suggest_returns_seeded_cities_and_handlers_sync_index()
    {
        var source = Substitute.For<IListingSearchSource>();
        var (manager, db, _, _) = CreateManager(source: source);

        var places = await manager.SuggestPlacesAsync("cai");
        Assert.True(places.IsSuccess);
        Assert.Contains(places.Value, p => p.Name == "Cairo" && p.CountryCode == "EG");

        var listingId = Guid.NewGuid();
        source.GetByIdAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingSearchDocument(
                listingId, "Nile Flat", "nile-flat", 30.04, 31.23, "apartment", "entire_place",
                4, 2, 9000, "USD", 0m, 0, [1, 7], "https://cdn/1.jpg", true, BaseNow));

        var ratings = Substitute.For<IListingRatingsProvider>();
        ratings.GetRatingSummaryAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingRatingSummary(4.85m, 6, 4.9m, 4.8m, 5.0m, 4.9m, 4.8m, 4.7m));

        var handler = new SearchIndexSyncHandlers(db, manager, source, ratings, NullLogger<SearchIndexSyncHandlers>.Instance);
        await handler.Handle(new ListingPublished(listingId, Guid.NewGuid(), "Nile Flat", "nile-flat", BaseNow), CancellationToken.None);

        var entry = await db.ListingIndex.FindAsync(listingId);
        Assert.NotNull(entry);
        Assert.Equal(9000L, entry!.BasePrice);

        await handler.Handle(new ListingPricingUpdated(listingId, 11000L, "USD", BaseNow.AddMinutes(5)), CancellationToken.None);
        await handler.Handle(new ReviewPublished(Guid.NewGuid(), Guid.NewGuid(), listingId, Guid.NewGuid(), Guid.NewGuid(), 5, BaseNow.AddMinutes(6)), CancellationToken.None);

        var updated = await db.ListingIndex.FindAsync(listingId);
        Assert.Equal(11000L, updated!.BasePrice);
        Assert.Equal(4.85m, updated.AvgRating);
        Assert.Equal(6, updated.RatingCount);

        await handler.Handle(new ListingUnpublished(listingId, Guid.NewGuid(), "deleted", BaseNow.AddMinutes(10)), CancellationToken.None);
        Assert.Null(await db.ListingIndex.FindAsync(listingId));
    }

    private static (SearchManager Manager, SearchDbContext Db, IListingSearchSource Source, IBookingAvailabilitySeam Availability)
        CreateManager(
            IListingSearchSource? source = null,
            IBookingAvailabilitySeam? availability = null,
            ISearchMetrics? metrics = null)
    {
        var options = new DbContextOptionsBuilder<SearchDbContext>()
            .UseInMemoryDatabase($"SearchUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new SearchDbContext(options);
        db.Database.EnsureCreated();

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var src = source ?? new NullListingSearchSource();
        var avail = availability ?? new NullBookingAvailabilitySeam();

        var manager = new SearchManager(
            db,
            src,
            avail,
            new SeededPlacesGeocodingService(db, new MemoryCache(new MemoryCacheOptions())),
            metrics ?? new NullSearchMetrics(),
            clock,
            NullLogger<SearchManager>.Instance);

        return (manager, db, src, avail);
    }
}
