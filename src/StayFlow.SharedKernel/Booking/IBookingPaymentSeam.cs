using StayFlow.SharedKernel.Common;

namespace StayFlow.SharedKernel.Booking;

public sealed record BookingCheckoutSnapshot(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    long TotalAmount,
    long AccommodationSubtotal,
    long CleaningFee,
    long GuestServiceFee,
    long HostServiceFee,
    string Currency,
    string Status,
    DateTimeOffset? HoldExpiresAt);

/// <summary>
/// Public seam exposed by Booking for Phase 5 (Payments) to read a booking's
/// immutable price snapshot, validate hold state, and extend checkout holds.
/// </summary>
public interface IBookingPaymentSeam
{
    Task<Result<BookingCheckoutSnapshot>> GetForCheckoutAsync(
        Guid bookingId,
        Guid guestId,
        CancellationToken cancellationToken = default);

    Task<Result<DateTimeOffset>> ExtendHoldForCheckoutAsync(
        Guid bookingId,
        Guid guestId,
        TimeSpan extension,
        CancellationToken cancellationToken = default);
}
