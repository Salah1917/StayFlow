using StayFlow.Modules.Notifications.Contracts;
using StayFlow.Modules.Notifications.Domain;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Notifications.Services;

public interface IEmailSender
{
    Task SendAsync(
        Notification notification,
        CancellationToken cancellationToken = default);
}

public interface INotificationQueue
{
    Task EnqueueAsync(
        Notification notification,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default);
}

public interface INotificationDeliveryLog
{
    Task RecordAttemptAsync(
        Guid notificationId,
        bool succeeded,
        string? errorMessage,
        int attemptNumber,
        CancellationToken cancellationToken = default);
}

public interface IUserEmailProvider
{
    Task<Result<string>> GetEmailAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Clean seam for pushing real-time in-app notifications over SignalR
/// (wired to the Chat/Notifications hub in Phase 6).
/// </summary>
public interface IRealtimeNotificationPusher
{
    Task PushAsync(
        Guid userId,
        NotificationResponse notification,
        CancellationToken cancellationToken = default);
}

public sealed class NoOpRealtimeNotificationPusher : IRealtimeNotificationPusher
{
    public Task PushAsync(
        Guid userId,
        NotificationResponse notification,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class InMemoryUserEmailProvider : IUserEmailProvider
{
    private readonly Dictionary<Guid, string> _emails = [];

    public IReadOnlyDictionary<Guid, string> Emails => _emails;

    public void Set(Guid userId, string email) => _emails[userId] = email;

    public Task<Result<string>> GetEmailAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (_emails.TryGetValue(userId, out var email))
        {
            return Task.FromResult(Result<string>.Success(email));
        }

        return Task.FromResult(Result<string>.Failure(
            new Error("user_email_not_found", $"No email is known for user {userId}.", ErrorType.NotFound)));
    }
}

public sealed class InMemoryEmailSender : IEmailSender
{
    private readonly List<Notification> _sent = [];

    public IReadOnlyList<Notification> Sent => _sent;

    public Task SendAsync(
        Notification notification,
        CancellationToken cancellationToken = default)
    {
        _sent.Add(notification);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryNotificationQueue : INotificationQueue
{
    private readonly List<(Notification Notification, TimeSpan? Delay)> _queued = [];

    public IReadOnlyList<(Notification Notification, TimeSpan? Delay)> Queued => _queued;

    public Task EnqueueAsync(
        Notification notification,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default)
    {
        _queued.Add((notification, delay));
        return Task.CompletedTask;
    }
}

public sealed class InMemoryNotificationDeliveryLog : INotificationDeliveryLog
{
    private readonly List<(Guid NotificationId, bool Succeeded, string? ErrorMessage, int AttemptNumber)> _attempts = [];

    public IReadOnlyList<(Guid NotificationId, bool Succeeded, string? ErrorMessage, int AttemptNumber)> Attempts =>
        _attempts;

    public Task RecordAttemptAsync(
        Guid notificationId,
        bool succeeded,
        string? errorMessage,
        int attemptNumber,
        CancellationToken cancellationToken = default)
    {
        _attempts.Add((notificationId, succeeded, errorMessage, attemptNumber));
        return Task.CompletedTask;
    }
}
