using MediatR;
using StayFlow.Modules.Notifications.Domain;
using StayFlow.Modules.Notifications.Services;
using StayFlow.SharedKernel.Events;

namespace StayFlow.Modules.Notifications.Handlers;

public sealed class UserRegisteredHandler(NotificationsManager notifications)
    : INotificationHandler<UserRegistered>
{
    public Task Handle(UserRegistered notification, CancellationToken cancellationToken) =>
        notifications.EnqueueEmailAsync(
            notification.UserId,
            notification.Email,
            NotificationType.Welcome,
            "Welcome to StayFlow",
            $"Hello {notification.FullName}, welcome to StayFlow! Please verify your email using the OTP sent to your inbox.",
            "welcome",
            $"{{\"user_id\":\"{notification.UserId}\"}}",
            cancellationToken);
}

public sealed class HostActivatedHandler(NotificationsManager notifications)
    : INotificationHandler<HostActivated>
{
    public async Task Handle(HostActivated notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.UserId,
            notification.Email,
            NotificationType.HostActivated,
            "You are now a StayFlow host",
            $"Hello {notification.FullName}, your host profile is active. You can now create and publish listings!",
            "host_activated",
            $"{{\"user_id\":\"{notification.UserId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.UserId,
            NotificationType.HostActivated,
            "Host mode activated",
            "Your host profile is active. Start creating your first listing!",
            $"{{\"user_id\":\"{notification.UserId}\"}}",
            cancellationToken);
    }
}

public sealed class UserVerificationApprovedHandler(NotificationsManager notifications)
    : INotificationHandler<UserVerificationApproved>
{
    public async Task Handle(UserVerificationApproved notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.UserId,
            string.Empty,
            NotificationType.VerificationApproved,
            "Identity verification approved",
            "Your identity verification has been approved. A verified badge is now displayed on your profile.",
            "verification_approved",
            $"{{\"verification_id\":\"{notification.VerificationId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.UserId,
            NotificationType.VerificationApproved,
            "Identity verified",
            "Your identity verification has been approved.",
            $"{{\"verification_id\":\"{notification.VerificationId}\"}}",
            cancellationToken);
    }
}

public sealed class ListingPublishedHandler(NotificationsManager notifications)
    : INotificationHandler<ListingPublished>
{
    public async Task Handle(ListingPublished notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.ListingPublished,
            "Your listing is live on StayFlow",
            $"Congratulations! Your listing \"{notification.Title}\" is now published and visible to guests.",
            "listing_published",
            $"{{\"listing_id\":\"{notification.ListingId}\",\"slug\":\"{notification.Slug}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.HostId,
            NotificationType.ListingPublished,
            "Listing published",
            $"Your listing \"{notification.Title}\" is now live.",
            $"{{\"listing_id\":\"{notification.ListingId}\"}}",
            cancellationToken);
    }
}

public sealed class BookingHeldHandler(NotificationsManager notifications)
    : INotificationHandler<BookingHeld>
{
    public async Task Handle(BookingHeld notification, CancellationToken cancellationToken)
    {
        await notifications.CreateInAppNotificationAsync(
            notification.HostId,
            NotificationType.BookingHeld,
            "New pending booking hold",
            $"A guest placed a hold on your listing for {notification.CheckIn:yyyy-MM-dd} to {notification.CheckOut:yyyy-MM-dd}.",
            $"{{\"booking_id\":\"{notification.BookingId}\",\"listing_id\":\"{notification.ListingId}\"}}",
            cancellationToken);

        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.BookingHeld,
            "New pending booking hold",
            $"A guest placed a hold for {notification.CheckIn:yyyy-MM-dd} to {notification.CheckOut:yyyy-MM-dd} (expires {notification.HoldExpiresAt:u}).",
            "booking_held",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);
    }
}

public sealed class BookingConfirmedHandler(NotificationsManager notifications)
    : INotificationHandler<BookingConfirmed>
{
    public async Task Handle(BookingConfirmed notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.GuestId,
            string.Empty,
            NotificationType.BookingConfirmed,
            $"Booking confirmed: {notification.ListingTitle}",
            $"Your booking ({notification.ConfirmationCode}) for {notification.CheckIn:yyyy-MM-dd} to {notification.CheckOut:yyyy-MM-dd} is confirmed.",
            "booking_confirmed_guest",
            $"{{\"booking_id\":\"{notification.BookingId}\",\"confirmation_code\":\"{notification.ConfirmationCode}\"}}",
            cancellationToken);

        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.BookingConfirmed,
            $"New confirmed reservation: {notification.ListingTitle}",
            $"Reservation {notification.ConfirmationCode} is confirmed for {notification.CheckIn:yyyy-MM-dd} to {notification.CheckOut:yyyy-MM-dd}.",
            "booking_confirmed_host",
            $"{{\"booking_id\":\"{notification.BookingId}\",\"confirmation_code\":\"{notification.ConfirmationCode}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.GuestId,
            NotificationType.BookingConfirmed,
            "Booking confirmed",
            $"Your stay at \"{notification.ListingTitle}\" ({notification.ConfirmationCode}) is confirmed.",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.HostId,
            NotificationType.BookingConfirmed,
            "New reservation confirmed",
            $"New confirmed reservation ({notification.ConfirmationCode}) for \"{notification.ListingTitle}\".",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);
    }
}

public sealed class BookingExpiredHandler(NotificationsManager notifications)
    : INotificationHandler<BookingExpired>
{
    public async Task Handle(BookingExpired notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.GuestId,
            string.Empty,
            NotificationType.BookingExpired,
            "Booking hold expired",
            $"Your booking hold for {notification.CheckIn:yyyy-MM-dd} to {notification.CheckOut:yyyy-MM-dd} has expired before payment completed.",
            "booking_expired",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.GuestId,
            NotificationType.BookingExpired,
            "Booking hold expired",
            $"Your hold for {notification.CheckIn:yyyy-MM-dd} to {notification.CheckOut:yyyy-MM-dd} has expired.",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);
    }
}

public sealed class BookingCancelledHandler(NotificationsManager notifications)
    : INotificationHandler<BookingCancelled>
{
    public async Task Handle(BookingCancelled notification, CancellationToken cancellationToken)
    {
        var notifyUserId = string.Equals(notification.CancelledByRole, "host", StringComparison.OrdinalIgnoreCase)
            ? notification.GuestId
            : notification.HostId;

        await notifications.EnqueueEmailAsync(
            notifyUserId,
            string.Empty,
            NotificationType.BookingCancelled,
            "Booking cancelled",
            $"Booking {notification.BookingId} was cancelled by {notification.CancelledByRole}. Refund amount: {notification.RefundAmount} {notification.Currency}.",
            "booking_cancelled",
            $"{{\"booking_id\":\"{notification.BookingId}\",\"refund_amount\":{notification.RefundAmount}}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notifyUserId,
            NotificationType.BookingCancelled,
            "Booking cancelled",
            $"Booking {notification.BookingId} was cancelled by {notification.CancelledByRole}.",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);
    }
}

public sealed class BookingCompletedHandler(NotificationsManager notifications)
    : INotificationHandler<BookingCompleted>
{
    public async Task Handle(BookingCompleted notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.GuestId,
            string.Empty,
            NotificationType.BookingCompleted,
            "How was your stay? Leave a review",
            "Your stay is complete! Your 14-day review window is now open.",
            "review_window_open",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.BookingCompleted,
            "Review your guest",
            "Your guest has checked out. Your 14-day window to leave a review is now open.",
            "review_window_open",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.GuestId,
            NotificationType.BookingCompleted,
            "Leave a review",
            "Your stay is complete! Share your experience within 14 days.",
            $"{{\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);
    }
}

public sealed class EscrowReleasedHandler(NotificationsManager notifications)
    : INotificationHandler<EscrowReleased>
{
    public async Task Handle(EscrowReleased notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.EscrowReleased,
            "Escrow funds released",
            $"Funds of {notification.HostPayoutAmount} {notification.Currency} for booking {notification.BookingId} are now available for payout.",
            "escrow_released",
            $"{{\"payment_id\":\"{notification.PaymentId}\",\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.HostId,
            NotificationType.EscrowReleased,
            "Funds available",
            $"Escrow of {notification.HostPayoutAmount} {notification.Currency} has been released.",
            $"{{\"payment_id\":\"{notification.PaymentId}\"}}",
            cancellationToken);
    }
}

public sealed class PayoutCompletedHandler(NotificationsManager notifications)
    : INotificationHandler<PayoutCompleted>
{
    public async Task Handle(PayoutCompleted notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.PayoutCompleted,
            "Payout completed",
            $"Your payout of {notification.Amount} {notification.Currency} (reference {notification.Reference}) has been sent.",
            "payout_completed",
            $"{{\"payout_id\":\"{notification.PayoutId}\",\"reference\":\"{notification.Reference}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.HostId,
            NotificationType.PayoutCompleted,
            "Payout sent",
            $"Your payout of {notification.Amount} {notification.Currency} is on the way.",
            $"{{\"payout_id\":\"{notification.PayoutId}\"}}",
            cancellationToken);
    }
}

public sealed class DisputeOpenedHandler(NotificationsManager notifications)
    : INotificationHandler<DisputeOpened>
{
    public async Task Handle(DisputeOpened notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.DisputeOpened,
            "Dispute opened on booking",
            $"A dispute was opened for booking {notification.BookingId}. Payout has been placed on hold pending review.",
            "dispute_opened",
            $"{{\"dispute_id\":\"{notification.DisputeId}\",\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.EnqueueEmailAsync(
            notification.GuestId,
            string.Empty,
            NotificationType.DisputeOpened,
            "Dispute received",
            $"Your issue report for booking {notification.BookingId} has been logged and is under review.",
            "dispute_opened",
            $"{{\"dispute_id\":\"{notification.DisputeId}\",\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);

        await notifications.CreateInAppNotificationAsync(
            notification.HostId,
            NotificationType.DisputeOpened,
            "Dispute opened",
            $"A dispute was opened for booking {notification.BookingId}.",
            $"{{\"dispute_id\":\"{notification.DisputeId}\"}}",
            cancellationToken);
    }
}

public sealed class DisputeResolvedHandler(NotificationsManager notifications)
    : INotificationHandler<DisputeResolved>
{
    public async Task Handle(DisputeResolved notification, CancellationToken cancellationToken)
    {
        await notifications.EnqueueEmailAsync(
            notification.GuestId,
            string.Empty,
            NotificationType.DisputeResolved,
            "Dispute resolved",
            $"Dispute {notification.DisputeId} for booking {notification.BookingId} was resolved ({notification.Resolution}).",
            "dispute_resolved",
            $"{{\"dispute_id\":\"{notification.DisputeId}\",\"resolution\":\"{notification.Resolution}\"}}",
            cancellationToken);

        await notifications.EnqueueEmailAsync(
            notification.HostId,
            string.Empty,
            NotificationType.DisputeResolved,
            "Dispute resolved",
            $"Dispute {notification.DisputeId} for booking {notification.BookingId} was resolved ({notification.Resolution}).",
            "dispute_resolved",
            $"{{\"dispute_id\":\"{notification.DisputeId}\",\"resolution\":\"{notification.Resolution}\"}}",
            cancellationToken);
    }
}

public sealed class ReviewPublishedHandler(NotificationsManager notifications)
    : INotificationHandler<ReviewPublished>
{
    public async Task Handle(ReviewPublished notification, CancellationToken cancellationToken)
    {
        await notifications.CreateInAppNotificationAsync(
            notification.RevieweeId,
            NotificationType.ReviewPublished,
            "New review published",
            $"A new review ({notification.OverallRating}/5) has been published for booking {notification.BookingId}.",
            $"{{\"review_id\":\"{notification.ReviewId}\",\"booking_id\":\"{notification.BookingId}\"}}",
            cancellationToken);
    }
}
