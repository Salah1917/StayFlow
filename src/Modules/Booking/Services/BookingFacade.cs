using StayFlow.Modules.Booking.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Booking.Services;

public sealed class BookingFacade(
    CalendarAndPricingManager calendarAndPricing,
    BookingManager bookings) : IBookingApi
{
    public Task<Result<IReadOnlyList<CalendarDayResponse>>> GetHostCalendarAsync(
        Guid listingId, Guid hostId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        calendarAndPricing.GetHostCalendarAsync(listingId, hostId, from, to, cancellationToken);

    public Task<Result<IReadOnlyList<PublicAvailabilityDayResponse>>> GetPublicAvailabilityAsync(
        string slug, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        calendarAndPricing.GetPublicAvailabilityAsync(slug, from, to, cancellationToken);

    public Task<Result<HostBlockResponse>> CreateHostBlockAsync(
        Guid listingId, Guid hostId, CreateHostBlockRequest request, CancellationToken cancellationToken = default) =>
        calendarAndPricing.CreateHostBlockAsync(listingId, hostId, request, cancellationToken);

    public Task<Result> DeleteHostBlockAsync(
        Guid listingId, Guid blockId, Guid hostId, CancellationToken cancellationToken = default) =>
        calendarAndPricing.DeleteHostBlockAsync(listingId, blockId, hostId, cancellationToken);

    public Task<Result<ListingPricingResponse>> GetPricingAsync(
        Guid listingId, Guid hostId, CancellationToken cancellationToken = default) =>
        calendarAndPricing.GetPricingAsync(listingId, hostId, cancellationToken);

    public Task<Result<ListingPricingResponse>> UpsertPricingAsync(
        Guid listingId, Guid hostId, UpsertListingPricingRequest request, CancellationToken cancellationToken = default) =>
        calendarAndPricing.UpsertPricingAsync(listingId, hostId, request, cancellationToken);

    public Task<Result<BookingSettingsResponse>> UpsertBookingSettingsAsync(
        Guid listingId, Guid hostId, UpsertBookingSettingsRequest request, CancellationToken cancellationToken = default) =>
        calendarAndPricing.UpsertBookingSettingsAsync(listingId, hostId, request, cancellationToken);

    public Task<Result<BookingQuoteResponse>> QuoteAsync(
        Guid guestId, BookingQuoteRequest request, CancellationToken cancellationToken = default) =>
        bookings.QuoteAsync(guestId, request, cancellationToken);

    public Task<Result<BookingResponse>> CreateBookingAsync(
        Guid guestId, CreateBookingRequest request, CancellationToken cancellationToken = default) =>
        bookings.CreateBookingAsync(guestId, request, cancellationToken);

    public Task<Result<PagedResult<TripSummaryResponse>>> GetGuestTripsAsync(
        Guid guestId, string? statusFilter, int page, int pageSize, CancellationToken cancellationToken = default) =>
        bookings.GetGuestTripsAsync(guestId, statusFilter, page, pageSize, cancellationToken);

    public Task<Result<PagedResult<HostReservationSummaryResponse>>> GetHostReservationsAsync(
        Guid hostId, Guid? listingId, string? statusFilter, int page, int pageSize, CancellationToken cancellationToken = default) =>
        bookings.GetHostReservationsAsync(hostId, listingId, statusFilter, page, pageSize, cancellationToken);

    public Task<Result<BookingDetailsResponse>> GetBookingDetailsAsync(
        Guid bookingId, Guid requesterId, CancellationToken cancellationToken = default) =>
        bookings.GetBookingDetailsAsync(bookingId, requesterId, cancellationToken);

    public Task<Result<ListingAccessResponse>> GetListingAccessAsync(
        Guid bookingId, Guid requesterId, CancellationToken cancellationToken = default) =>
        bookings.GetListingAccessAsync(bookingId, requesterId, cancellationToken);

    public Task<Result<CancellationPreviewResponse>> GetCancellationPreviewAsync(
        Guid bookingId, Guid requesterId, CancellationToken cancellationToken = default) =>
        bookings.GetCancellationPreviewAsync(bookingId, requesterId, cancellationToken);

    public Task<Result<BookingResponse>> CancelBookingAsync(
        Guid bookingId, Guid requesterId, CancelBookingRequest request, CancellationToken cancellationToken = default) =>
        bookings.CancelBookingAsync(bookingId, requesterId, request, cancellationToken);

    public Task<Result<BookingResponse>> AcceptBookingRequestAsync(
        Guid bookingId, Guid hostId, CancellationToken cancellationToken = default) =>
        bookings.AcceptBookingRequestAsync(bookingId, hostId, cancellationToken);

    public Task<Result<BookingResponse>> DeclineBookingRequestAsync(
        Guid bookingId, Guid hostId, string? reason, CancellationToken cancellationToken = default) =>
        bookings.DeclineBookingRequestAsync(bookingId, hostId, reason, cancellationToken);
}
