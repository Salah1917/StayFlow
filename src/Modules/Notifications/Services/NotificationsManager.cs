using Microsoft.Extensions.Logging;
using StayFlow.Modules.Notifications.Contracts;
using StayFlow.Modules.Notifications.Data;
using StayFlow.Modules.Notifications.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Notifications.Services;

public sealed class NotificationsManager(
    INotificationRepository repository,
    INotificationQueue notificationQueue,
    IUserEmailProvider userEmailProvider,
    IRealtimeNotificationPusher realtimePusher,
    IClock clock,
    ILogger<NotificationsManager> logger) : INotificationsApi
{
    public async Task<Result<NotificationsListResponse>> GetNotificationsAsync(
        Guid userId,
        bool? unreadOnly,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return Fail<NotificationsListResponse>("user_id_required", "A user id is required.", ErrorType.Validation);
        }

        if (page < 1)
        {
            return Fail<NotificationsListResponse>("page_invalid", "Page must be at least one.", ErrorType.Validation);
        }

        if (pageSize < 1 || pageSize > 100)
        {
            return Fail<NotificationsListResponse>("page_size_invalid", "Page size must be between one and 100.", ErrorType.Validation);
        }

        var notifications = await repository.GetByUserAsync(userId, unreadOnly, page, pageSize, cancellationToken);
        var totalCount = await repository.CountByUserAsync(userId, unreadOnly, cancellationToken);
        var unreadCount = await repository.CountUnreadByUserAsync(userId, cancellationToken);

        return Success(new NotificationsListResponse(
            notifications.Select(Map).ToList(),
            page,
            pageSize,
            totalCount,
            unreadCount));
    }

    public async Task<Result> MarkAsReadAsync(
        Guid userId,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return Fail("user_id_required", "A user id is required.", ErrorType.Validation);
        }

        var notification = await repository.FindByIdAsync(notificationId, cancellationToken);
        if (notification is null)
        {
            return Fail("notification_not_found", "The notification was not found.", ErrorType.NotFound);
        }

        if (notification.UserId != userId)
        {
            return Fail("not_notification_owner", "You do not own this notification.", ErrorType.Forbidden);
        }

        var result = notification.MarkAsRead(clock);
        if (!result.IsSuccess)
        {
            return Fail(result.Error!);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<int>> MarkAllAsReadAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return Fail<int>("user_id_required", "A user id is required.", ErrorType.Validation);
        }

        var unread = (await repository.GetUnreadTrackedByUserAsync(userId, cancellationToken)).ToList();
        foreach (var notification in unread)
        {
            notification.MarkAsRead(clock);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Success(unread.Count);
    }

    public async Task<Result<NotificationPreferenceResponse>> GetPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return Fail<NotificationPreferenceResponse>("user_id_required", "A user id is required.", ErrorType.Validation);
        }

        var preference = await repository.FindPreferenceByUserIdAsync(userId, cancellationToken);
        if (preference is null)
        {
            var created = NotificationPreference.Create(userId, emailEnabled: true, promotionalEmailsEnabled: true, "en", clock);
            if (!created.IsSuccess)
            {
                return Fail<NotificationPreferenceResponse>(created.Error!);
            }

            await repository.AddPreferenceAsync(created.Value, cancellationToken);
            preference = created.Value;
        }

        return Success(MapPreference(preference));
    }

    public async Task<Result<NotificationPreferenceResponse>> UpdatePreferencesAsync(
        Guid userId,
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return Fail<NotificationPreferenceResponse>("user_id_required", "A user id is required.", ErrorType.Validation);
        }

        if (string.IsNullOrWhiteSpace(request.Language))
        {
            return Fail<NotificationPreferenceResponse>("language_required", "A language is required.", ErrorType.Validation);
        }

        if (request.Language.Length > NotificationPreference.MaxLanguageLength)
        {
            return Fail<NotificationPreferenceResponse>(
                "language_too_long",
                $"Language cannot exceed {NotificationPreference.MaxLanguageLength} characters.",
                ErrorType.Validation);
        }

        var preference = await repository.FindPreferenceByUserIdAsync(userId, cancellationToken);
        if (preference is null)
        {
            var created = NotificationPreference.Create(
                userId,
                request.EmailEnabled,
                request.PromotionalEmailsEnabled,
                request.Language,
                clock);
            if (!created.IsSuccess)
            {
                return Fail<NotificationPreferenceResponse>(created.Error!);
            }

            await repository.AddPreferenceAsync(created.Value, cancellationToken);
            return Success(MapPreference(created.Value));
        }

        var result = preference.Update(
            request.EmailEnabled,
            request.PromotionalEmailsEnabled,
            request.Language,
            clock);
        if (!result.IsSuccess)
        {
            return Fail<NotificationPreferenceResponse>(result.Error!);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Success(MapPreference(preference));
    }

    public async Task<Result<Notification>> CreateInAppNotificationAsync(
        Guid userId,
        NotificationType type,
        string subject,
        string body,
        string? metadata = null,
        CancellationToken cancellationToken = default)
    {
        var created = Notification.Create(
            userId,
            NotificationChannel.InApp,
            type,
            string.Empty,
            subject,
            body,
            "in_app",
            metadata,
            clock);

        if (!created.IsSuccess)
        {
            return created;
        }

        await repository.AddAsync(created.Value, cancellationToken);
        await realtimePusher.PushAsync(userId, Map(created.Value), cancellationToken);
        return created;
    }

    /// <summary>
    /// Creates a pending email notification and enqueues it for Hangfire background
    /// delivery (never sending synchronously inside a domain event handler).
    /// Transactional emails bypass opt-out preferences.
    /// </summary>
    public async Task<Result<Notification>> EnqueueEmailAsync(
        Guid userId,
        string recipientEmail,
        NotificationType type,
        string subject,
        string body,
        string templateName,
        string? metadata = null,
        CancellationToken cancellationToken = default)
    {
        var isTransactional = Notification.IsTransactionalType(type);
        if (!isTransactional)
        {
            var preference = await repository.FindPreferenceByUserIdAsync(userId, cancellationToken);
            if (preference is not null && !preference.CanReceive(type))
            {
                logger.LogInformation(
                    "Suppressed non-transactional email {NotificationType} for user {UserId} due to preferences",
                    type,
                    userId);
                return Result<Notification>.Failure(
                    new Error("promotional_opted_out", "The user has opted out of promotional emails.", ErrorType.Forbidden));
            }
        }

        if (string.IsNullOrWhiteSpace(recipientEmail))
        {
            var emailResult = await userEmailProvider.GetEmailAsync(userId, cancellationToken);
            if (!emailResult.IsSuccess)
            {
                return Result<Notification>.Failure(
                    new Error("user_email_not_found", emailResult.Error!.Description, ErrorType.NotFound));
            }

            recipientEmail = emailResult.Value!;
        }

        var created = Notification.Create(
            userId,
            NotificationChannel.Email,
            type,
            recipientEmail,
            subject,
            body,
            templateName,
            metadata,
            clock);

        if (!created.IsSuccess)
        {
            return created;
        }

        await repository.AddAsync(created.Value, cancellationToken);
        await notificationQueue.EnqueueAsync(created.Value, delay: null, cancellationToken);

        logger.LogInformation(
            "Enqueued email notification {NotificationId} ({NotificationType}) for user {UserId}",
            created.Value.Id,
            type,
            userId);

        return created;
    }

    private static NotificationResponse Map(Notification notification) =>
        new(
            notification.Id,
            notification.UserId,
            notification.Channel.ToString(),
            notification.Type.ToString(),
            notification.RecipientEmail,
            notification.Subject,
            notification.Body,
            notification.Status.ToString(),
            notification.ReadAt.HasValue,
            notification.CreatedAt,
            notification.SentAt,
            notification.RetryCount);

    private static NotificationPreferenceResponse MapPreference(NotificationPreference preference) =>
        new(
            preference.Id,
            preference.UserId,
            preference.EmailEnabled,
            preference.PromotionalEmailsEnabled,
            preference.Language,
            preference.CreatedAt,
            preference.UpdatedAt);

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type = ErrorType.Failure) =>
        Result<T>.Failure(new Error(code, description, type));

    private static Result<T> Success<T>(T value) => Result<T>.Success(value);

    private static Result Fail(Error error) => Result.Failure(error);

    private static Result Fail(string code, string description, ErrorType type = ErrorType.Failure) =>
        Result.Failure(new Error(code, description, type));
}
