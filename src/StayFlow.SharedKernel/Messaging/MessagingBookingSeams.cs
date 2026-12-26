namespace StayFlow.SharedKernel.Messaging;

public interface IMessagingBookingSeam
{
    Task<string?> GetLatestBookingStatusAsync(
        Guid listingId,
        Guid guestId,
        CancellationToken cancellationToken = default);

    Task<bool> HasConfirmedBookingAsync(
        Guid listingId,
        Guid guestId,
        CancellationToken cancellationToken = default);
}

public sealed record UpcomingCheckInSummary(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    string ConfirmationCode);

public interface IHostUpcomingCheckInsProvider
{
    Task<IReadOnlyList<UpcomingCheckInSummary>> GetUpcomingCheckInsAsync(
        Guid hostId,
        int limit = 10,
        CancellationToken cancellationToken = default);
}
