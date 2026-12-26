using MediatR;
using StayFlow.Modules.Booking.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Events;

namespace StayFlow.Modules.Booking.Handlers;

public sealed class PaymentSucceededHandler(BookingManager bookingManager)
    : INotificationHandler<PaymentSucceeded>
{
    public Task Handle(PaymentSucceeded notification, CancellationToken cancellationToken) =>
        bookingManager.HandlePaymentSucceededAsync(notification, cancellationToken);
}

public sealed class UserBannedCancelBookingsHandler(BookingManager bookingManager)
    : INotificationHandler<UserStatusChanged>
{
    public Task Handle(UserStatusChanged notification, CancellationToken cancellationToken)
    {
        if (notification.NewStatus != AccountStatus.Banned)
        {
            return Task.CompletedTask;
        }

        return bookingManager.CancelFutureBookingsForBannedHostAsync(
            notification.UserId,
            notification.Reason,
            cancellationToken);
    }
}
