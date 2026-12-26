using Hangfire;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Notifications.Data;
using StayFlow.Modules.Notifications.Domain;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Notifications.Services;

/// <summary>
/// Hangfire-backed queue for asynchronous email delivery.
/// </summary>
public sealed class HangfireNotificationQueue(IBackgroundJobClient backgroundJobs) : INotificationQueue
{
    public Task EnqueueAsync(
        Notification notification,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default)
    {
        if (delay is { } d && d > TimeSpan.Zero)
        {
            backgroundJobs.Schedule<NotificationEmailJob>(
                job => job.SendAsync(notification.Id, CancellationToken.None),
                d);
        }
        else
        {
            backgroundJobs.Enqueue<NotificationEmailJob>(
                job => job.SendAsync(notification.Id, CancellationToken.None));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Background job executed by Hangfire with 3 automatic retries and exponential backoff.
/// </summary>
public sealed class NotificationEmailJob(
    INotificationRepository repository,
    IEmailSender emailSender,
    INotificationDeliveryLog deliveryLog,
    IClock clock,
    ILogger<NotificationEmailJob> logger)
{
    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [30, 120, 300])]
    public async Task SendAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        var notification = await repository.FindByIdAsync(notificationId, cancellationToken);
        if (notification is null || notification.Status == NotificationStatus.Sent || notification.Status == NotificationStatus.Suppressed)
        {
            return;
        }

        var attempt = notification.RetryCount + 1;
        try
        {
            await emailSender.SendAsync(notification, cancellationToken);
            notification.MarkSent(clock);
            await repository.SaveChangesAsync(cancellationToken);

            await deliveryLog.RecordAttemptAsync(notification.Id, succeeded: true, null, attempt, cancellationToken);
            logger.LogInformation("Delivered email notification {NotificationId} on attempt {Attempt}", notification.Id, attempt);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var backoff = TimeSpan.FromSeconds(Math.Pow(2, attempt) * 15);
            notification.MarkFailed(attempt, backoff, clock);
            await repository.SaveChangesAsync(cancellationToken);

            await deliveryLog.RecordAttemptAsync(notification.Id, succeeded: false, ex.Message, attempt, cancellationToken);
            logger.LogWarning(ex, "Failed email notification {NotificationId} on attempt {Attempt}", notification.Id, attempt);
            throw;
        }
    }
}
