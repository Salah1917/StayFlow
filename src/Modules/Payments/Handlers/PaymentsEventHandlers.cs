using MediatR;
using StayFlow.Modules.Payments.Services;
using StayFlow.SharedKernel.Events;

namespace StayFlow.Modules.Payments.Handlers;

public sealed class BookingCheckedInHandler(PaymentsManager paymentsManager)
    : INotificationHandler<BookingCheckedIn>
{
    public Task Handle(BookingCheckedIn notification, CancellationToken cancellationToken) =>
        paymentsManager.HandleBookingCheckedInAsync(notification, cancellationToken);
}

public sealed class BookingCancelledHandler(PaymentsManager paymentsManager)
    : INotificationHandler<BookingCancelled>
{
    public Task Handle(BookingCancelled notification, CancellationToken cancellationToken) =>
        paymentsManager.HandleRefundRequestAsync(
            notification.BookingId,
            notification.RefundAmount,
            notification.Reason ?? $"Booking cancelled by {notification.CancelledByRole}",
            $"cancel:{notification.BookingId:N}",
            cancellationToken);
}

public sealed class PaymentRefundRequestedHandler(PaymentsManager paymentsManager)
    : INotificationHandler<PaymentRefundRequested>
{
    public Task Handle(PaymentRefundRequested notification, CancellationToken cancellationToken) =>
        paymentsManager.HandleRefundRequestAsync(
            notification.BookingId,
            notification.RefundAmount,
            notification.Reason,
            $"late-refund:{notification.BookingId:N}:{notification.PaymentId:N}",
            cancellationToken);
}
