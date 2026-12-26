using StayFlow.Modules.Booking.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Booking;

public interface IBookingApi
{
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
}
