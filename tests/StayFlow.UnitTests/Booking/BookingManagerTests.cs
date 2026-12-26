using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.Modules.Booking.Handlers;
using StayFlow.Modules.Booking.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Booking;

public sealed class BookingManagerTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task QuoteAsync_validates_rules_infants_exclusion_and_returns_unavailable_on_overlap()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var (manager, db, _, _, _, _) = await CreateSeededScenarioAsync(listingId, hostId, minNights: 2, maxNights: 10);

        // Host quoting own listing -> 403
        var selfQuote = await manager.QuoteAsync(hostId, new BookingQuoteRequest(
            listingId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13), new GuestCountsDto(2, 0, 0)));
        Assert.False(selfQuote.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, selfQuote.Error!.Type);

        // 1 night < min_nights (2) -> 422
        var tooShort = await manager.QuoteAsync(guestId, new BookingQuoteRequest(
            listingId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 11), new GuestCountsDto(2, 0, 0)));
        Assert.False(tooShort.IsSuccess);
        Assert.Equal(ErrorType.Validation, tooShort.Error!.Type);

        // Infants do NOT count toward max_guests (max=4: 3 adults + 1 child + 2 infants = OK; 4 adults + 1 child = 422)
        var infantsOk = await manager.QuoteAsync(guestId, new BookingQuoteRequest(
            listingId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13), new GuestCountsDto(3, 1, 2)));
        Assert.True(infantsOk.IsSuccess);
        Assert.True(infantsOk.Value.Available);

        var tooManyGuests = await manager.QuoteAsync(guestId, new BookingQuoteRequest(
            listingId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13), new GuestCountsDto(4, 1, 0)));
        Assert.False(tooManyGuests.IsSuccess);
        Assert.Equal(ErrorType.Validation, tooManyGuests.Error!.Type);

        // Overlapping calendar entry -> 200 { available: false, reason: "dates_unavailable" }
        db.CalendarEntries.Add(CalendarEntry.CreateHostBlock(
            listingId, new DateOnly(2027, 1, 11), new DateOnly(2027, 1, 12), "maint", BaseNow));
        await db.SaveChangesAsync();

        var unavailable = await manager.QuoteAsync(guestId, new BookingQuoteRequest(
            listingId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13), new GuestCountsDto(2, 0, 0)));
        Assert.True(unavailable.IsSuccess);
        Assert.False(unavailable.Value.Available);
        Assert.Equal("dates_unavailable", unavailable.Value.Reason);
    }

    [Fact]
    public async Task CreateBooking_creates_hold_and_calendar_entry_and_blocks_duplicate_pending_by_same_guest()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var (manager, db, publisher, _, _, _) = await CreateSeededScenarioAsync(listingId, hostId);

        var created = await manager.CreateBookingAsync(guestId, new CreateBookingRequest(
            listingId, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 5), new GuestCountsDto(2, 0, 0), "Hello!"));

        Assert.True(created.IsSuccess);
        Assert.Equal("pending_payment", created.Value.Status);
        Assert.Equal(BaseNow.AddMinutes(15), created.Value.HoldExpiresAt);
        Assert.Equal(12, created.Value.ConfirmationCode.Length);
        Assert.Single(db.CalendarEntries);
        await publisher.Received(1).Publish(Arg.Is<BookingHeld>(e => e.BookingId == created.Value.Id), Arg.Any<CancellationToken>());

        // Duplicate overlapping pending booking by same guest -> 409 with existing_booking_id
        var dup = await manager.CreateBookingAsync(guestId, new CreateBookingRequest(
            listingId, new DateOnly(2027, 2, 3), new DateOnly(2027, 2, 6), new GuestCountsDto(2, 0, 0), null));
        Assert.False(dup.IsSuccess);
        Assert.Equal(ErrorType.Conflict, dup.Error!.Type);
        Assert.Equal(created.Value.Id, dup.Error.Metadata!["existing_booking_id"]);
    }

    [Fact]
    public async Task LatePayment_edge_cases_reacquire_free_dates_refund_taken_dates_and_ignore_duplicates()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var (manager, db, publisher, outboxStore, outboxScheduler, clock) = await CreateSeededScenarioAsync(listingId, hostId);

        // Booking 1: normal confirmation + duplicate idempotency
        var b1 = await manager.CreateBookingAsync(guestId, new CreateBookingRequest(
            listingId, new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 4), new GuestCountsDto(2, 0, 0), null));

        var payment1 = new PaymentSucceeded(Guid.NewGuid(), b1.Value.Id, guestId, hostId, b1.Value.Total, "USD", BaseNow.AddMinutes(2));
        Assert.True((await manager.HandlePaymentSucceededAsync(payment1)).IsSuccess);
        await outboxStore.Received(1).EnqueueAsync(Arg.Any<OutboxMessage>(), Arg.Any<CancellationToken>());
        outboxScheduler.Received(1).EnqueueProcessMessage(Arg.Any<Guid>());

        // Duplicate PaymentSucceeded -> idempotent no-op (no second outbox message)
        Assert.True((await manager.HandlePaymentSucceededAsync(payment1)).IsSuccess);
        await outboxStore.Received(1).EnqueueAsync(Arg.Any<OutboxMessage>(), Arg.Any<CancellationToken>());

        // Booking 2: expires, dates remain free -> late PaymentSucceeded re-acquires calendar entry & confirms
        var b2 = await manager.CreateBookingAsync(Guid.NewGuid(), new CreateBookingRequest(
            listingId, new DateOnly(2027, 3, 10), new DateOnly(2027, 3, 12), new GuestCountsDto(2, 0, 0), null));
        clock.UtcNow.Returns(BaseNow.AddMinutes(20));
        Assert.Equal(1, await manager.ExpirePendingHoldsAsync());

        var payment2 = new PaymentSucceeded(Guid.NewGuid(), b2.Value.Id, b2.Value.GuestId, hostId, b2.Value.Total, "USD", BaseNow.AddMinutes(25));
        Assert.True((await manager.HandlePaymentSucceededAsync(payment2)).IsSuccess);
        var b2Reloaded = await db.Bookings.FindAsync(b2.Value.Id);
        Assert.Equal(BookingStatus.Confirmed, b2Reloaded!.Status);

        // Booking 3: expires, ANOTHER guest takes those dates, then late PaymentSucceeded arrives -> refund requested, NOT confirmed
        var b3 = await manager.CreateBookingAsync(Guid.NewGuid(), new CreateBookingRequest(
            listingId, new DateOnly(2027, 4, 1), new DateOnly(2027, 4, 5), new GuestCountsDto(2, 0, 0), null));
        clock.UtcNow.Returns(BaseNow.AddMinutes(50));
        Assert.Equal(1, await manager.ExpirePendingHoldsAsync());

        // Another guest books overlapping dates
        var b4 = await manager.CreateBookingAsync(Guid.NewGuid(), new CreateBookingRequest(
            listingId, new DateOnly(2027, 4, 2), new DateOnly(2027, 4, 4), new GuestCountsDto(2, 0, 0), null));
        Assert.True(b4.IsSuccess);

        var payment3 = new PaymentSucceeded(Guid.NewGuid(), b3.Value.Id, b3.Value.GuestId, hostId, b3.Value.Total, "USD", BaseNow.AddMinutes(55));
        Assert.True((await manager.HandlePaymentSucceededAsync(payment3)).IsSuccess);

        var b3Reloaded = await db.Bookings.FindAsync(b3.Value.Id);
        Assert.Equal(BookingStatus.Expired, b3Reloaded!.Status);
        await publisher.Received(1).Publish(
            Arg.Is<PaymentRefundRequested>(r => r.BookingId == b3.Value.Id && r.RefundAmount == b3.Value.Total),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequestToBook_accept_decline_listing_access_and_lifecycle_jobs_work()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var (manager, db, publisher, _, _, clock) = await CreateSeededScenarioAsync(
            listingId, hostId, instantBook: false);

        // Request-to-book creates 'requested' with 24h hold
        var reqBooking = await manager.CreateBookingAsync(guestId, new CreateBookingRequest(
            listingId, new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 4), new GuestCountsDto(2, 0, 0), "Excited!"));
        Assert.True(reqBooking.IsSuccess);
        Assert.Equal("requested", reqBooking.Value.Status);
        Assert.Equal(BaseNow.AddHours(24), reqBooking.Value.HoldExpiresAt);

        // Access details forbidden before confirmation
        var deniedAccess = await manager.GetListingAccessAsync(reqBooking.Value.Id, guestId);
        Assert.False(deniedAccess.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, deniedAccess.Error!.Type);

        // Non-owner cannot accept
        var badAccept = await manager.AcceptBookingRequestAsync(reqBooking.Value.Id, Guid.NewGuid());
        Assert.False(badAccept.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, badAccept.Error!.Type);

        // Host accepts -> pending_payment
        var accepted = await manager.AcceptBookingRequestAsync(reqBooking.Value.Id, hostId);
        Assert.True(accepted.IsSuccess);
        Assert.Equal("pending_payment", accepted.Value.Status);

        // Payment confirms
        await manager.HandlePaymentSucceededAsync(new PaymentSucceeded(
            Guid.NewGuid(), reqBooking.Value.Id, guestId, hostId, reqBooking.Value.Total, "USD", BaseNow.AddHours(1)));

        // Access details now allowed
        var access = await manager.GetListingAccessAsync(reqBooking.Value.Id, guestId);
        Assert.True(access.IsSuccess);
        Assert.Equal("12 Nile St", access.Value.ExactAddress.Line1);

        // Check-in job transitions confirmed -> in_stay at listing local check-in time (2027-05-01 15:00 UTC)
        clock.UtcNow.Returns(new DateTimeOffset(2027, 5, 1, 15, 0, 0, TimeSpan.Zero));
        Assert.Equal(1, await manager.TransitionDueCheckInsAsync());
        Assert.Equal(0, await manager.TransitionDueCheckInsAsync()); // idempotent
        await publisher.Received(1).Publish(Arg.Is<BookingCheckedIn>(e => e.BookingId == reqBooking.Value.Id), Arg.Any<CancellationToken>());

        // Check-out job transitions in_stay -> completed at 2027-05-04 11:00 UTC
        clock.UtcNow.Returns(new DateTimeOffset(2027, 5, 4, 11, 0, 0, TimeSpan.Zero));
        Assert.Equal(1, await manager.TransitionDueCheckOutsAsync());
        Assert.Equal(0, await manager.TransitionDueCheckOutsAsync()); // idempotent
        await publisher.Received(1).Publish(Arg.Is<BookingCompleted>(e => e.BookingId == reqBooking.Value.Id), Arg.Any<CancellationToken>());

        // Cancel after check-out returns 409
        var lateCancel = await manager.CancelBookingAsync(reqBooking.Value.Id, guestId, new CancelBookingRequest("too late"));
        Assert.False(lateCancel.IsSuccess);
        Assert.Equal(ErrorType.Conflict, lateCancel.Error!.Type);
    }

    [Fact]
    public async Task UserBanned_handler_cancels_future_bookings_with_full_guest_refunds_and_frees_dates()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var (manager, db, publisher, _, _, _) = await CreateSeededScenarioAsync(listingId, hostId);
        var created = await manager.CreateBookingAsync(guestId, new CreateBookingRequest(
            listingId, new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 5), new GuestCountsDto(2, 0, 0), null));
        await manager.HandlePaymentSucceededAsync(new PaymentSucceeded(
            Guid.NewGuid(), created.Value.Id, guestId, hostId, created.Value.Total, "USD", BaseNow.AddMinutes(2)));

        var handler = new UserBannedCancelBookingsHandler(manager);
        await handler.Handle(
            new UserStatusChanged(hostId, AccountStatus.Active, AccountStatus.Banned, "fraud", Guid.NewGuid(), BaseNow.AddMinutes(10)),
            CancellationToken.None);

        var reloaded = await db.Bookings.FindAsync(created.Value.Id);
        Assert.Equal(BookingStatus.CancelledByHost, reloaded!.Status);
        Assert.Equal(created.Value.Total, reloaded.RefundAmount);
        Assert.All(db.CalendarEntries, e => Assert.False(e.IsActive));
        await publisher.Received(1).Publish(
            Arg.Is<BookingCancelled>(c => c.BookingId == created.Value.Id && c.RefundAmount == created.Value.Total && c.CancelledByRole == "host"),
            Arg.Any<CancellationToken>());
    }

    private static async Task<(
        BookingManager Manager,
        BookingDbContext Db,
        IPublisher Publisher,
        IOutboxStore OutboxStore,
        IOutboxJobScheduler OutboxScheduler,
        IClock Clock)>
        CreateSeededScenarioAsync(
            Guid listingId,
            Guid hostId,
            bool instantBook = true,
            int minNights = 1,
            int maxNights = 30)
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseInMemoryDatabase($"BookingManagerTests_{Guid.NewGuid():N}")
            .Options;
        var db = new BookingDbContext(options);

        db.ListingPricings.Add(ListingPricing.CreateOrUpdate(
            null, listingId, 10000, 12000, "USD", 2000, 10, 20, [], [], null, 0, null, 0, null, 0, BaseNow));
        db.ListingBookingSettings.Add(ListingBookingSettings.CreateOrUpdate(
            null, listingId, minNights, maxNights, 0, 365, "15:00", "11:00", instantBook, BaseNow));
        await db.SaveChangesAsync();

        var lookup = Substitute.For<IListingLookupProvider>();
        lookup.GetByIdAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingLookupDto(listingId, hostId, "Nile Flat", "nile-flat", "UTC", true, "moderate", 4));
        lookup.GetAccessDetailsAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingAccessDetailsDto(listingId, "Nile Flat", "12 Nile St", "Cairo", "Cairo", "EG", "11511", 30.04, 31.23, "22:00-08:00", false, false, false));

        var userSnapshots = Substitute.For<IUserProfileSnapshotProvider>();
        userSnapshots.GetProfileSnapshotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => new UserProfileSnapshot(call.Arg<Guid>(), "Amira Hassan", "+201000000", "https://cdn/a.jpg"));

        var publisher = Substitute.For<IPublisher>();
        var outboxStore = Substitute.For<IOutboxStore>();
        var outboxScheduler = Substitute.For<IOutboxJobScheduler>();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var manager = new BookingManager(
            new BookingRepository(db),
            new BookingCalendarRepository(db),
            lookup,
            userSnapshots,
            new NullConversationThreadResolver(),
            new PricingCalculator(),
            outboxStore,
            new SystemTextOutboxEventSerializer(),
            outboxScheduler,
            new NullBookingMetrics(),
            new CorrelationContext(),
            publisher,
            clock,
            Options.Create(new BookingFeeOptions { GuestServiceFeePercent = 12m, HostServiceFeePercent = 3m }),
            NullLogger<BookingManager>.Instance);

        return (manager, db, publisher, outboxStore, outboxScheduler, clock);
    }
}
