using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Booking.Services;

public sealed class BookingInfoProvider(
    IBookingCalendarRepository repository,
    BookingDbContext db,
    IClock clock) : IListingBookingInfoProvider
{
    public async Task<ListingPricingSnapshot?> GetPricingAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var pricing = await repository.FindPricingAsync(listingId, cancellationToken);
        return pricing is null
            ? null
            : new ListingPricingSnapshot(
                pricing.BasePrice,
                pricing.WeekendPrice,
                pricing.Currency,
                pricing.CleaningFee,
                pricing.WeeklyDiscountPercent,
                pricing.MonthlyDiscountPercent);
    }

    public async Task<ListingBookingSettingsSnapshot?> GetBookingSettingsAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var settings = await repository.FindBookingSettingsAsync(listingId, cancellationToken);
        return settings is null
            ? null
            : new ListingBookingSettingsSnapshot(
                settings.MinNights,
                settings.MaxNights,
                settings.AdvanceNoticeDays,
                settings.BookingWindowDays,
                settings.CheckInTime.ToString("HH:mm"),
                settings.CheckOutTime.ToString("HH:mm"),
                settings.InstantBook);
    }

    public async Task<bool> HasFutureBookingsAsync(Guid listingId, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var hasBookingRows = await db.Bookings.AnyAsync(
            b => b.ListingId == listingId
                && (b.Status == BookingStatus.Confirmed
                    || b.Status == BookingStatus.PendingPayment
                    || b.Status == BookingStatus.Requested
                    || b.Status == BookingStatus.InStay)
                && b.CheckOut > today,
            cancellationToken);

        if (hasBookingRows)
        {
            return true;
        }

        return await repository.HasActiveFutureBookingsAsync(listingId, today, cancellationToken);
    }
}

public sealed class DefaultListingLookupStub : IListingLookupProvider
{
    public Task<ListingLookupDto?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingLookupDto?>(null);

    public Task<ListingLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingLookupDto?>(null);

    public Task<ListingAccessDetailsDto?> GetAccessDetailsAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingAccessDetailsDto?>(null);
}
