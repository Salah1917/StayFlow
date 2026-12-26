namespace StayFlow.Modules.Payments.Services;

public sealed class PaymentsLifecycleJobs(PaymentsManager paymentsManager)
{
    public Task ReleaseDueEscrowsAsync(CancellationToken cancellationToken = default) =>
        paymentsManager.ReleaseDueEscrowsAsync(batchSize: 50, cancellationToken);

    public Task RunWeeklyPayoutsAsync(CancellationToken cancellationToken = default) =>
        paymentsManager.RunWeeklyPayoutsAsync(cancellationToken);
}
