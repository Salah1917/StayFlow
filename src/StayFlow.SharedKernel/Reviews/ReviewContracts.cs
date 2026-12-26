namespace StayFlow.SharedKernel.Reviews;

public sealed record BookingReviewContext(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    DateOnly CheckOut,
    DateTimeOffset CompletedAtUtc,
    bool IsCompleted);

public interface IBookingReviewSeam
{
    Task<BookingReviewContext?> GetForReviewAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default);
}
