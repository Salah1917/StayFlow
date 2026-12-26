using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.Modules.Booking.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Booking;

public sealed class CalendarAndSettingsTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ListingPricing_rejects_out_of_bounds_prices_and_overlapping_seasonal_rules()
    {
        Assert.Throws<DomainException>(() => ListingPricing.CreateOrUpdate(
            null, Guid.NewGuid(), 100, null, "USD", 0, 0, 0, [], [], null, 0, null, 0, null, 0, BaseNow));

        Assert.Throws<DomainException>(() => ListingPricing.CreateOrUpdate(
            null, Guid.NewGuid(), 50_000_000, null, "USD", 0, 0, 0, [], [], null, 0, null, 0, null, 0, BaseNow));

        Assert.Throws<DomainException>(() => ListingPricing.CreateOrUpdate(
            null, Guid.NewGuid(), 8000, null, "USD", 0, 0, 0,
            [
                new SeasonalPriceRule(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 28), 12000),
                new SeasonalPriceRule(new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 5), 14000)
            ],
            [], null, 0, null, 0, null, 0, BaseNow));
    }

    [Fact]
    public void ListingBookingSettings_rejects_min_nights_greater_than_max_nights()
    {
        Assert.Throws<DomainException>(() => ListingBookingSettings.CreateOrUpdate(
            null, Guid.NewGuid(), minNights: 5, maxNights: 3, 1, 365, "15:00", "11:00", true, BaseNow));
    }

    [Fact]
    public async Task Host_calendar_blocks_and_public_availability_work_and_reject_overlaps()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var otherHostId = Guid.NewGuid();

        var lookup = Substitute.For<IListingLookupProvider>();
        lookup.GetByIdAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingLookupDto(listingId, hostId, "Villa One", "villa-1", "Africa/Cairo", true, "moderate", 4));
        lookup.GetBySlugAsync("villa-1", Arg.Any<CancellationToken>())
            .Returns(new ListingLookupDto(listingId, hostId, "Villa One", "villa-1", "Africa/Cairo", true, "moderate", 4));

        var publisher = Substitute.For<IPublisher>();
        var (manager, db) = CreateManager(lookup, publisher);

        // Configure pricing & settings
        var pricingResult = await manager.UpsertPricingAsync(listingId, hostId, new UpsertListingPricingRequest(
            8000, 10000, "USD", 2000, 10, 20, null, null, null));
        Assert.True(pricingResult.IsSuccess);
        await publisher.Received(1).Publish(Arg.Any<ListingPricingUpdated>(), Arg.Any<CancellationToken>());

        var settingsResult = await manager.UpsertBookingSettingsAsync(listingId, hostId, new UpsertBookingSettingsRequest(
            2, 30, 1, 365, "15:00", "11:00", true));
        Assert.True(settingsResult.IsSuccess);

        // Non-owner blocked with 403
        var nonOwnerCal = await manager.GetHostCalendarAsync(listingId, otherHostId, new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 5));
        Assert.False(nonOwnerCal.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, nonOwnerCal.Error!.Type);

        // Range > 366 days blocked with 422
        var tooLong = await manager.GetHostCalendarAsync(listingId, hostId, new DateOnly(2027, 1, 1), new DateOnly(2028, 1, 5));
        Assert.False(tooLong.IsSuccess);
        Assert.Equal(ErrorType.Validation, tooLong.Error!.Type);

        // Create host block [Jan 10, Jan 15)
        var block1 = await manager.CreateHostBlockAsync(listingId, hostId, new CreateHostBlockRequest(
            new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 15), "maintenance"));
        Assert.True(block1.IsSuccess);

        // Overlapping block [Jan 12, Jan 18) -> 409 Conflict
        var overlap = await manager.CreateHostBlockAsync(listingId, hostId, new CreateHostBlockRequest(
            new DateOnly(2027, 1, 12), new DateOnly(2027, 1, 18), "overlap"));
        Assert.False(overlap.IsSuccess);
        Assert.Equal(ErrorType.Conflict, overlap.Error!.Type);
        Assert.Equal("dates_unavailable", overlap.Error.Code);

        // Adjacent block [Jan 15, Jan 18) succeeds (half-open [) bounds)
        var adjacent = await manager.CreateHostBlockAsync(listingId, hostId, new CreateHostBlockRequest(
            new DateOnly(2027, 1, 15), new DateOnly(2027, 1, 18), "back-to-back"));
        Assert.True(adjacent.IsSuccess);

        // Add a guest booking [Jan 20, Jan 22)
        var bookingId = Guid.NewGuid();
        db.CalendarEntries.Add(CalendarEntry.CreateGuestBooking(
            listingId, bookingId, new DateOnly(2027, 1, 20), new DateOnly(2027, 1, 22), BaseNow));
        await db.SaveChangesAsync();

        // Expand host calendar [Jan 9, Jan 23)
        var hostCal = await manager.GetHostCalendarAsync(listingId, hostId, new DateOnly(2027, 1, 9), new DateOnly(2027, 1, 23));
        Assert.True(hostCal.IsSuccess);
        Assert.Equal(14, hostCal.Value.Count);
        Assert.Equal("available", hostCal.Value.Single(d => d.Date == new DateOnly(2027, 1, 9)).Status);
        Assert.Equal("blocked", hostCal.Value.Single(d => d.Date == new DateOnly(2027, 1, 10)).Status);
        Assert.Equal("booked", hostCal.Value.Single(d => d.Date == new DateOnly(2027, 1, 20)).Status);
        Assert.Equal(bookingId, hostCal.Value.Single(d => d.Date == new DateOnly(2027, 1, 20)).BookingId);
        Assert.Equal("available", hostCal.Value.Single(d => d.Date == new DateOnly(2027, 1, 22)).Status);

        // Public availability hides booking IDs and exposes available/unavailable only
        var pubAvail = await manager.GetPublicAvailabilityAsync("villa-1", new DateOnly(2027, 1, 9), new DateOnly(2027, 1, 23));
        Assert.True(pubAvail.IsSuccess);
        Assert.Equal("available", pubAvail.Value.Single(d => d.Date == new DateOnly(2027, 1, 9)).Status);
        Assert.Equal("unavailable", pubAvail.Value.Single(d => d.Date == new DateOnly(2027, 1, 10)).Status);
        Assert.Equal("unavailable", pubAvail.Value.Single(d => d.Date == new DateOnly(2027, 1, 20)).Status);

        // Delete first block -> Jan 10..14 become available again
        var deleted = await manager.DeleteHostBlockAsync(listingId, block1.Value.Id, hostId);
        Assert.True(deleted.IsSuccess);

        var pubAfterDelete = await manager.GetPublicAvailabilityAsync("villa-1", new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 12));
        Assert.All(pubAfterDelete.Value, d => Assert.Equal("available", d.Status));
    }

    [Fact]
    public void BookingCalendarRepository_detects_Postgres_23P01_exclusion_violation()
    {
        var pgEx = new PostgresException("conflicting key value violates exclusion constraint", "ERROR", "ERROR", "23P01");
        var dbEx = new DbUpdateException("exclusion", pgEx);

        Assert.True(BookingCalendarRepository.IsExclusionViolation(dbEx));
    }

    private static (CalendarAndPricingManager Manager, BookingDbContext Db) CreateManager(
        IListingLookupProvider lookup,
        IPublisher publisher)
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseInMemoryDatabase($"BookingUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new BookingDbContext(options);

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var manager = new CalendarAndPricingManager(
            new BookingCalendarRepository(db),
            lookup,
            publisher,
            clock,
            NullLogger<CalendarAndPricingManager>.Instance);

        return (manager, db);
    }
}
