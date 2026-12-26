using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Modules.Listings.Authorization;
using StayFlow.Modules.Listings.Contracts;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Domain;
using StayFlow.Modules.Listings.Handlers;
using StayFlow.Modules.Listings.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Listings;

public sealed class ListingsModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(-91, 31.23, "Africa/Cairo")]
    [InlineData(91, 31.23, "Africa/Cairo")]
    [InlineData(30.04, -181, "Africa/Cairo")]
    [InlineData(30.04, 181, "Africa/Cairo")]
    [InlineData(30.04, 31.23, "Mars/Olympus")]
    [InlineData(30.04, 31.23, "InvalidTimeZone")]
    public void Listing_Create_rejects_invalid_coordinates_or_time_zones(double lat, double lng, string timeZone)
    {
        Assert.Throws<DomainException>(() => Listing.Create(
            Guid.NewGuid(),
            "Sunny Nile Apartment",
            new string('a', 60),
            "apartment",
            "entire_place",
            4,
            2,
            2,
            1.5m,
            new ListingAddress("12 Nile St", "Cairo", "Cairo", "EG", "11511"),
            lat,
            lng,
            timeZone,
            new HouseRules(false, false, false, "22:00-08:00"),
            "moderate",
            BaseNow));
    }

    [Fact]
    public void ApproximateLocationCalculator_obscures_coordinates_deterministically_within_300m()
    {
        var listingId = Guid.NewGuid();
        const double exactLat = 30.0444;
        const double exactLng = 31.2357;

        var (lat1, lng1) = ApproximateLocationCalculator.Obscure(listingId, exactLat, exactLng);
        var (lat2, lng2) = ApproximateLocationCalculator.Obscure(listingId, exactLat, exactLng);

        Assert.Equal(lat1, lat2);
        Assert.Equal(lng1, lng2);
        Assert.NotEqual(exactLat, lat1);

        var distanceMeters = HaversineMeters(exactLat, exactLng, lat1, lng1);
        Assert.InRange(distanceMeters, 100.0, 300.0);
    }

    [Fact]
    public void PublishChecklist_returns_all_failed_rules_and_succeeds_when_complete()
    {
        var listing = Listing.Create(
            Guid.NewGuid(),
            "Cozy Loft",
            "Too short", // < 50 chars
            "apartment",
            "entire_place",
            2,
            1,
            1,
            1.0m,
            new ListingAddress("12 Nile St", "Cairo", "Cairo", "EG", "11511"),
            30.0444,
            31.2357,
            "Africa/Cairo",
            new HouseRules(false, false, false, "22:00-08:00"),
            "moderate",
            BaseNow);

        var failures = listing.ValidatePublishChecklist(photoCount: 2, basePriceMinorUnits: null, hostHasPayoutMethod: false);
        Assert.Equal(4, failures.Count);
        Assert.Contains(failures, f => f.Code == "description_too_short");
        Assert.Contains(failures, f => f.Code == "insufficient_photos");
        Assert.Contains(failures, f => f.Code == "base_price_missing");
        Assert.Contains(failures, f => f.Code == "payout_method_missing");

        var validListing = Listing.Create(
            Guid.NewGuid(),
            "Cozy Loft in Zamalek",
            new string('x', 80),
            "apartment",
            "entire_place",
            2,
            1,
            1,
            1.0m,
            new ListingAddress("12 Nile St", "Cairo", "Cairo", "EG", "11511"),
            30.0444,
            31.2357,
            "Africa/Cairo",
            new HouseRules(false, false, false, "22:00-08:00"),
            "moderate",
            BaseNow);

        var pass = validListing.ValidatePublishChecklist(photoCount: 5, basePriceMinorUnits: 8000, hostHasPayoutMethod: true);
        Assert.Empty(pass);
    }

    [Fact]
    public async Task Create_amenities_publish_public_details_and_wishlist_lifecycle_work()
    {
        var photos = Substitute.For<IListingPhotosProvider>();
        var hostSummary = Substitute.For<IHostSummaryProvider>();
        var bookingInfo = Substitute.For<IListingBookingInfoProvider>();
        var ratings = Substitute.For<IListingRatingsProvider>();
        var publisher = Substitute.For<IPublisher>();

        var (manager, db, _, _) = CreateManager(photos, hostSummary, bookingInfo, ratings, publisher);
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var create = await manager.CreateListingAsync(hostId, ValidRequest(new string('d', 70)));
        Assert.True(create.IsSuccess);
        var listingId = create.Value.Id;
        var slug = create.Value.Slug;
        Assert.Equal("draft", create.Value.Status);

        // Amenities: unknown ID returns 422
        var badAmenities = await manager.SetListingAmenitiesAsync(listingId, hostId, new SetListingAmenitiesRequest([1, 999]));
        Assert.False(badAmenities.IsSuccess);
        Assert.Equal(ErrorType.Validation, badAmenities.Error!.Type);

        var goodAmenities = await manager.SetListingAmenitiesAsync(listingId, hostId, new SetListingAmenitiesRequest([1, 2]));
        Assert.True(goodAmenities.IsSuccess);

        // Draft listing hidden from anonymous public view (404), visible to owner
        var anonDraft = await manager.GetPublicListingBySlugAsync(slug, viewerUserId: null, viewerIsAdmin: false);
        Assert.False(anonDraft.IsSuccess);
        Assert.Equal(ErrorType.NotFound, anonDraft.Error!.Type);

        var ownerPreview = await manager.GetPublicListingBySlugAsync(slug, viewerUserId: hostId, viewerIsAdmin: false);
        Assert.True(ownerPreview.IsSuccess);

        // Publish fails checklist before photos/pricing/payout
        var failedPublish = await manager.PublishListingAsync(listingId, hostId);
        Assert.False(failedPublish.IsSuccess);
        Assert.Equal(ErrorType.Validation, failedPublish.Error!.Type);
        Assert.True(failedPublish.Error.Metadata!.ContainsKey("failed_rules"));

        // Satisfy checklist seams and publish
        photos.GetPhotoCountAsync(listingId, Arg.Any<CancellationToken>()).Returns(5);
        photos.GetPhotosAsync(listingId, Arg.Any<CancellationToken>())
            .Returns([new ListingPhotoItem(Guid.NewGuid(), 0, true, null, "t", "m", "l", "o")]);
        bookingInfo.GetPricingAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingPricingSnapshot(8000, 10000, "USD", 2500, 10, 20));
        hostSummary.GetHostSummaryAsync(hostId, Arg.Any<CancellationToken>())
            .Returns(new ListingHostSummary(hostId, "Sara", null, BaseNow, true, "within_hours", 98m, true));
        ratings.GetRatingSummaryAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingRatingSummary(4.9m, 12, 5m, 4.9m, 5m, 4.8m, 5m, 4.8m));

        var published = await manager.PublishListingAsync(listingId, hostId);
        Assert.True(published.IsSuccess);
        Assert.Equal("published", published.Value.Status);
        await publisher.Received(1).Publish(Arg.Is<ListingPublished>(e => e.ListingId == listingId), Arg.Any<CancellationToken>());

        // Wishlist add (idempotent) + public details shows is_wishlisted = true
        Assert.True((await manager.AddToWishlistAsync(guestId, listingId)).IsSuccess);
        Assert.True((await manager.AddToWishlistAsync(guestId, listingId)).IsSuccess);

        var publicDetails = await manager.GetPublicListingBySlugAsync(slug, guestId, viewerIsAdmin: false);
        Assert.True(publicDetails.IsSuccess);
        Assert.True(publicDetails.Value.IsWishlisted);
        Assert.Equal(2, publicDetails.Value.Amenities.Count);
        Assert.NotEqual(30.0444, publicDetails.Value.ApproximateLocation.Lat);

        // Soft delete blocked if future bookings exist (409)
        bookingInfo.HasFutureBookingsAsync(listingId, Arg.Any<CancellationToken>()).Returns(true);
        var blockedDelete = await manager.SoftDeleteListingAsync(listingId, hostId);
        Assert.False(blockedDelete.IsSuccess);
        Assert.Equal(ErrorType.Conflict, blockedDelete.Error!.Type);

        // Unpublish -> wishlist flags as unavailable
        Assert.True((await manager.UnpublishListingAsync(listingId, hostId)).IsSuccess);
        var wishlist = await manager.GetWishlistAsync(guestId, 1, 20);
        Assert.True(wishlist.IsSuccess);
        var wishItem = Assert.Single(wishlist.Value.Items);
        Assert.True(wishItem.Unavailable);
        Assert.Equal("unavailable", wishItem.AvailabilityHint);
    }

    [Fact]
    public async Task UserBanned_unpublishes_host_listings_and_ListingOwnerHandler_enforces_ownership()
    {
        var (_, db, cache, publisher) = CreateManager();
        var hostId = Guid.NewGuid();
        var otherHostId = Guid.NewGuid();

        var listing = Listing.Create(
            hostId,
            "Villa Nile",
            new string('a', 60),
            "villa",
            "entire_place",
            6,
            3,
            4,
            2m,
            new ListingAddress("1 Nile", "Cairo", "Cairo", "EG", "11511"),
            30.0444,
            31.2357,
            "Africa/Cairo",
            new HouseRules(false, true, false, "23:00-07:00"),
            "strict",
            BaseNow);
        listing.Publish(BaseNow);
        db.Listings.Add(listing);
        await db.SaveChangesAsync();

        // Authorization handler check
        var handler = new ListingOwnerAuthorizationHandler();
        var ownerPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("user_id", hostId.ToString())], "Test"));
        var otherPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("user_id", otherHostId.ToString())], "Test"));

        var ownerAuth = new AuthorizationHandlerContext([new ListingOwnerRequirement()], ownerPrincipal, hostId);
        await handler.HandleAsync(ownerAuth);
        Assert.True(ownerAuth.HasSucceeded);

        var otherAuth = new AuthorizationHandlerContext([new ListingOwnerRequirement()], otherPrincipal, hostId);
        await handler.HandleAsync(otherAuth);
        Assert.False(otherAuth.HasSucceeded);

        // User banned handler unpublishes listings
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow.AddHours(1));
        var banHandler = new UserBannedUnpublishListingsHandler(db, cache, publisher, clock);
        await banHandler.Handle(
            new UserStatusChanged(hostId, AccountStatus.Active, AccountStatus.Banned, "ToS violation", Guid.NewGuid(), BaseNow.AddHours(1)),
            CancellationToken.None);

        var reloaded = await db.Listings.FirstAsync(l => l.Id == listing.Id);
        Assert.Equal(ListingStatus.Unpublished, reloaded.Status);
        await publisher.Received(1).Publish(
            Arg.Is<ListingUnpublished>(e => e.ListingId == listing.Id && e.HostId == hostId),
            Arg.Any<CancellationToken>());
    }

    private static (ListingsManager Manager, ListingsDbContext Db, PublicListingCache PublicCache, IPublisher Publisher) CreateManager(
        IListingPhotosProvider? photos = null,
        IHostSummaryProvider? hostSummary = null,
        IListingBookingInfoProvider? bookingInfo = null,
        IListingRatingsProvider? ratings = null,
        IPublisher? publisher = null)
    {
        var options = new DbContextOptionsBuilder<ListingsDbContext>()
            .UseInMemoryDatabase($"ListingsUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new ListingsDbContext(options);

        // Seed test amenities for InMemory (HasData requires EnsureCreated)
        db.Database.EnsureCreated();

        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var amenitiesCache = new AmenitiesCache(memoryCache);
        var publicCache = new PublicListingCache(memoryCache);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);
        var pub = publisher ?? Substitute.For<IPublisher>();

        var manager = new ListingsManager(
            new ListingsRepository(db),
            amenitiesCache,
            publicCache,
            photos ?? new NullListingPhotosProvider(),
            hostSummary ?? new NullHostSummaryProvider(),
            bookingInfo ?? new NullListingBookingInfoProvider(),
            ratings ?? new NullListingRatingsProvider(),
            pub,
            clock,
            NullLogger<ListingsManager>.Instance);

        return (manager, db, publicCache, pub);
    }

    private static CreateOrUpdateListingRequest ValidRequest(string description) => new(
        "Sunny Zamalek Flat",
        description,
        "apartment",
        "entire_place",
        4,
        2,
        3,
        1.5m,
        new ListingAddressDto("14 Brazil St", "Cairo", "Cairo", "EG", "11211"),
        new ListingLocationDto(30.0444, 31.2357),
        "Africa/Cairo",
        null,
        new HouseRulesDto(false, false, false, "22:00-08:00"),
        "moderate");

    private static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6_371_000.0;
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
