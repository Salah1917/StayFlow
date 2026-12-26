using Microsoft.Extensions.Logging;

namespace StayFlow.Modules.Payments.Services;

public sealed class PaymentsLifecycleJobs(
    PaymentsManager paymentsManager,
    ILogger<PaymentsLifecycleJobs> logger)
{
    public async Task ReleaseDueEscrowsAsync(CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Starting Hangfire job payments-release-due-escrows");
        try
        {
            var released = await paymentsManager.ReleaseDueEscrowsAsync(batchSize: 50, cancellationToken);
            logger.LogInformation("Completed Hangfire job payments-release-due-escrows (released={ReleasedCount})", released);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Hangfire job payments-release-due-escrows failed");
            throw;
        }
    }

    public async Task RunWeeklyPayoutsAsync(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting Hangfire job payments-weekly-payouts");
        try
        {
            var completed = await paymentsManager.RunWeeklyPayoutsAsync(cancellationToken);
            logger.LogInformation("Completed Hangfire job payments-weekly-payouts (payouts_completed={PayoutsCompleted})", completed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Hangfire job payments-weekly-payouts failed");
            throw;
        }
    }
}
