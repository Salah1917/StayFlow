using Microsoft.Extensions.Logging;

namespace StayFlow.Modules.Booking.Services;

/// <summary>
/// Hangfire recurring jobs for hold expiry (1 min), check-in transitions (15 min),
/// and check-out transitions (15 min). All operations are idempotent and protected
/// by optimistic concurrency (<c>xmin</c>).
/// </summary>
public sealed class BookingLifecycleJobs(
    BookingManager bookingManager,
    ILogger<BookingLifecycleJobs> logger)
{
    public async Task ExpireHoldsAsync(CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting Hangfire job booking-expire-holds");
        try
        {
            var count = await bookingManager.ExpirePendingHoldsAsync(batchSize: 50, cancellationToken);
            logger.LogInformation("Completed Hangfire job booking-expire-holds (expired={ExpiredCount})", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Hangfire job booking-expire-holds failed");
            throw;
        }
    }

    public async Task ProcessCheckInsAsync(CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting Hangfire job booking-checkin-transitions");
        try
        {
            var count = await bookingManager.TransitionDueCheckInsAsync(batchSize: 100, cancellationToken);
            logger.LogInformation("Completed Hangfire job booking-checkin-transitions (transitioned={CheckedInCount})", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Hangfire job booking-checkin-transitions failed");
            throw;
        }
    }

    public async Task ProcessCheckOutsAsync(CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting Hangfire job booking-checkout-transitions");
        try
        {
            var count = await bookingManager.TransitionDueCheckOutsAsync(batchSize: 100, cancellationToken);
            logger.LogInformation("Completed Hangfire job booking-checkout-transitions (transitioned={CompletedCount})", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Hangfire job booking-checkout-transitions failed");
            throw;
        }
    }
}
