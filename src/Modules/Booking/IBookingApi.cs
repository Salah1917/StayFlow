using StayFlow.Modules.Booking.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Booking;

public interface IBookingApi
{
    // Phase 3 — Calendar & Pricing
    Task<Result<IReadOnlyList<CalendarDayResponse>>> GetHostCalendarAsync(
        Guid listingId,
        Guid hostId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<PublicAvailabilityDayResponse>>> GetPublicAvailabilityAsync(
        string slug,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<Result<HostBlockResponse>> CreateHostBlockAsync(
        Guid listingId,
        Guid hostId,
        CreateHostBlockRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteHostBlockAsync(
        Guid listingId,
        Guid blockId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<ListingPricingResponse>> GetPricingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<ListingPricingResponse>> UpsertPricingAsync(
        Guid listingId,
        Guid hostId,
        UpsertListingPricingRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BookingSettingsResponse>> UpsertBookingSettingsAsync(
        Guid listingId,
        Guid hostId,
        UpsertBookingSettingsRequest request,
        CancellationToken cancellationToken = default);

    // Phase 4 — Booking Engine
    Task<Result<BookingQuoteResponse>> QuoteAsync(
        Guid guestId,
        BookingQuoteRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BookingResponse>> CreateBookingAsync(
        Guid guestId,
        CreateBookingRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<TripSummaryResponse>>> GetGuestTripsAsync(
        Guid guestId,
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<HostReservationSummaryResponse>>> GetHostReservationsAsync(
        Guid hostId,
        Guid? listingId,
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<BookingDetailsResponse>> GetBookingDetailsAsync(
        Guid bookingId,
        Guid requesterId,
        CancellationToken cancellationToken = default);

    Task<Result<ListingAccessResponse>> GetListingAccessAsync(
        Guid bookingId,
        Guid requesterId,
        CancellationToken cancellationToken = default);

    Task<Result<CancellationPreviewResponse>> GetCancellationPreviewAsync(
        Guid bookingId,
        Guid requesterId,
        CancellationToken cancellationToken = default);

    Task<Result<BookingResponse>> CancelBookingAsync(
        Guid bookingId,
        Guid requesterId,
        CancelBookingRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BookingResponse>> AcceptBookingRequestAsync(
        Guid bookingId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<BookingResponse>> DeclineBookingRequestAsync(
        Guid bookingId,
        Guid hostId,
        string? reason,
        CancellationToken cancellationToken = default);
}
