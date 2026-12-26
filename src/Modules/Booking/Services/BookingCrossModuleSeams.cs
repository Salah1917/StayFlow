using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Reviews;
using StayFlow.SharedKernel.Search;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Booking.Services;

public sealed class BookingCrossModuleSeams(
    BookingDbContext db,
    PricingCalculator pricingCalculator,
    IOptions<BookingFeeOptions> feeOptions,
    IClock clock) :
    IBookingAvailabilitySeam,
    IBookingReviewSeam,
    IMessagingBookingSeam,
    IHostUpcomingCheckInsProvider
{
    public async Task<IReadOnlySet<Guid>> GetUnavailableListingIdsAsync(
        IReadOnlyCollection<Guid> listingIds,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default)
    {
        if (listingIds.Count == 0 || checkIn >= checkOut)
        {
            return new HashSet<Guid>();
        }

        if (db.Database.IsNpgsql())
        {
            var range = CalendarEntry.CreateRange(checkIn, checkOut);
            var blockedIds = await db.CalendarEntries
                .AsNoTracking()
                .Where(e => listingIds.Contains(e.ListingId) && e.IsActive && e.StayRange.Overlaps(range))
                .Select(e => e.ListingId)
                .Distinct()
                .ToListAsync(cancellationToken);

            return blockedIds.ToHashSet();
        }

        var entries = await db.CalendarEntries
            .AsNoTracking()
            .Where(e => listingIds.Contains(e.ListingId) && e.IsActive)
            .ToListAsync(cancellationToken);

        return entries.Where(e => e.Overlaps(checkIn, checkOut)).Select(e => e.ListingId).ToHashSet();
    }

    public async Task<IReadOnlyDictionary<Guid, long>> CalculateTotalPricesAsync(
        IReadOnlyCollection<Guid> listingIds,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default)
    {
        if (listingIds.Count == 0 || checkIn >= checkOut)
        {
            return new Dictionary<Guid, long>();
        }

        var pricings = await db.ListingPricings
            .AsNoTracking()
            .Where(p => listingIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        var quoteDate = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var result = new Dictionary<Guid, long>(pricings.Count);
        foreach (var pricing in pricings)
        {
            var quote = pricingCalculator.Calculate(
                pricing,
                checkIn,
                checkOut,
                quoteDate,
                feeOptions.Value.GuestServiceFeePercent);
            result[pricing.Id] = quote.Total.Amount;
        }

        return result;
    }

    public async Task<BookingReviewContext?> GetForReviewAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default)
    {
        var booking = await db.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

        if (booking is null)
        {
            return null;
        }

        return new BookingReviewContext(
            booking.Id,
            booking.ListingId,
            booking.GuestId,
            booking.HostId,
            booking.CheckOut,
            booking.CompletedAt ?? BookingTimeZoneHelper.ToUtcInstant(booking.CheckOut, booking.CheckOutTime, booking.ListingTimeZone),
            booking.Status == BookingStatus.Completed);
    }

    public async Task<string?> GetLatestBookingStatusAsync(
        Guid listingId,
        Guid guestId,
        CancellationToken cancellationToken = default)
    {
        var latest = await db.Bookings
            .AsNoTracking()
            .Where(b => b.ListingId == listingId && b.GuestId == guestId)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => (BookingStatus?)b.Status)
            .FirstOrDefaultAsync(cancellationToken);

        return latest.HasValue ? BookingStateMachine.ToSnakeCase(latest.Value) : null;
    }

    public Task<bool> HasConfirmedBookingAsync(
        Guid listingId,
        Guid guestId,
        CancellationToken cancellationToken = default)
    {
        return db.Bookings
            .AsNoTracking()
            .AnyAsync(
                b => b.ListingId == listingId
                    && b.GuestId == guestId
                    && (b.Status == BookingStatus.Confirmed
                        || b.Status == BookingStatus.InStay
                        || b.Status == BookingStatus.Completed),
                cancellationToken);
    }

    public async Task<IReadOnlyList<UpcomingCheckInSummary>> GetUpcomingCheckInsAsync(
        Guid hostId,
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var items = await db.Bookings
            .AsNoTracking()
            .Where(b => b.HostId == hostId && b.Status == BookingStatus.Confirmed && b.CheckIn >= today)
            .OrderBy(b => b.CheckIn)
            .Take(Math.Clamp(limit, 1, 50))
            .ToListAsync(cancellationToken);

        return items.Select(b => new UpcomingCheckInSummary(
            b.Id, b.ListingId, b.GuestId, b.CheckIn, b.CheckOut, b.ConfirmationCode)).ToArray();
    }
}
