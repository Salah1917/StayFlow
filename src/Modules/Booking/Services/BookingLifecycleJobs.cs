namespace StayFlow.Modules.Booking.Services;

/// <summary>
/// Hangfire recurring jobs for hold expiry (1 min), check-in transitions (15 min),
/// and check-out transitions (15 min). All operations are idempotent and protected
/// by optimistic concurrency (<c>xmin</c>).
/// </summary>
public sealed class BookingLifecycleJobs(BookingManager bookingManager)
{
    public Task ExpireHoldsAsync(CancellationToken cancellationToken = default) =>
        bookingManager.ExpirePendingHoldsAsync(batchSize: 50, cancellationToken);

    public Task ProcessCheckInsAsync(CancellationToken cancellationToken = default) =>
        bookingManager.TransitionDueCheckInsAsync(batchSize: 100, cancellationToken);

    public Task ProcessCheckOutsAsync(CancellationToken cancellationToken = default) =>
        bookingManager.TransitionDueCheckOutsAsync(batchSize: 100, cancellationToken);
}
