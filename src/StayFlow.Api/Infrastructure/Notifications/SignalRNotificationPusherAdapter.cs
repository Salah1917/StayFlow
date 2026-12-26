using StayFlow.Modules.Messaging;
using StayFlow.Modules.Notifications.Contracts;
using StayFlow.Modules.Notifications.Services;

namespace StayFlow.Api.Infrastructure.Notifications;

public sealed class SignalRNotificationPusherAdapter(IMessagingApi messaging) : IRealtimeNotificationPusher
{
    public Task PushAsync(
        Guid userId,
        NotificationResponse notification,
        CancellationToken cancellationToken = default) =>
        messaging.PushNotificationAsync(userId, notification, cancellationToken);
}
