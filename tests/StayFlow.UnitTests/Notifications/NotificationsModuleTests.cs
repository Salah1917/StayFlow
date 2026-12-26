using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StayFlow.Modules.Notifications.Contracts;
using StayFlow.Modules.Notifications.Data;
using StayFlow.Modules.Notifications.Domain;
using StayFlow.Modules.Notifications.Handlers;
using StayFlow.Modules.Notifications.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Notifications;

public sealed class NotificationsModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Transactional_emails_cannot_be_disabled_while_promotional_emails_respect_preferences()
    {
        var (manager, _, _, queue, emailProvider, _, _) = CreateManager();
        var userId = Guid.NewGuid();
        emailProvider.Set(userId, "guest@example.com");

        // User disables all email / promotional preferences
        var updatedPrefs = await manager.UpdatePreferencesAsync(
            userId,
            new UpdateNotificationPreferencesRequest(EmailEnabled: false, PromotionalEmailsEnabled: false, "en"));
        Assert.True(updatedPrefs.IsSuccess);

        // Promotional email is suppressed
        var promo = await manager.EnqueueEmailAsync(
            userId,
            string.Empty,
            NotificationType.ListingPublished,
            "Your listing is live",
            "Tips for hosts...",
            "listing_published");
        Assert.False(promo.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, promo.Error!.Type);
        Assert.Empty(queue.Queued);

        // Transactional email STILL gets enqueued
        var receipt = await manager.EnqueueEmailAsync(
            userId,
            string.Empty,
            NotificationType.BookingConfirmed,
            "Booking confirmed",
            "Your booking is confirmed!",
            "booking_confirmed_guest");
        Assert.True(receipt.IsSuccess);
        Assert.Single(queue.Queued);
        Assert.Equal(NotificationStatus.Pending, receipt.Value.Status);
    }

    [Fact]
    public async Task NotificationEmailJob_sends_and_marks_sent_and_marks_failed_on_smtp_error()
    {
        var (_, db, _, _, _, _, clock) = CreateManager();
        var repo = new NotificationRepository(db);

        var created = Notification.Create(
            Guid.NewGuid(),
            NotificationChannel.Email,
            NotificationType.BookingConfirmed,
            "guest@example.com",
            "Confirmed",
            "Body",
            "booking_confirmed",
            null,
            clock);
        await repo.AddAsync(created.Value);

        var failingSender = Substitute.For<IEmailSender>();
        failingSender.SendAsync(Arg.Any<Notification>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("SMTP down"));

        var deliveryLog = new InMemoryNotificationDeliveryLog();
        var job = new NotificationEmailJob(repo, failingSender, deliveryLog, clock, NullLogger<NotificationEmailJob>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => job.SendAsync(created.Value.Id));

        var failed = await repo.FindByIdAsync(created.Value.Id);
        Assert.Equal(NotificationStatus.Failed, failed!.Status);
        Assert.Equal(1, failed.RetryCount);
        Assert.Single(deliveryLog.Attempts);
        Assert.False(deliveryLog.Attempts[0].Succeeded);

        // Second attempt succeeds
        var okSender = new InMemoryEmailSender();
        var retryJob = new NotificationEmailJob(repo, okSender, deliveryLog, clock, NullLogger<NotificationEmailJob>.Instance);
        await retryJob.SendAsync(created.Value.Id);

        var sent = await repo.FindByIdAsync(created.Value.Id);
        Assert.Equal(NotificationStatus.Sent, sent!.Status);
        Assert.Single(okSender.Sent);
    }

    [Fact]
    public async Task All_13_domain_event_handlers_enqueue_jobs_and_push_in_app_notifications()
    {
        var (manager, _, _, queue, emailProvider, realtimePusher, _) = CreateManager();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var listingId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        emailProvider.Set(guestId, "guest@example.com");
        emailProvider.Set(hostId, "host@example.com");

        await new UserRegisteredHandler(manager).Handle(
            new UserRegistered(guestId, "guest@example.com", "Guest User", "guest", BaseNow), CancellationToken.None);
        await new HostActivatedHandler(manager).Handle(
            new HostActivated(hostId, "host@example.com", "Host User", BaseNow), CancellationToken.None);
        await new ListingPublishedHandler(manager).Handle(
            new ListingPublished(listingId, hostId, "Sunny Villa", "sunny-villa", BaseNow), CancellationToken.None);
        await new BookingHeldHandler(manager).Handle(
            new BookingHeld(bookingId, listingId, guestId, hostId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 15), 50000, "USD", BaseNow.AddMinutes(15), BaseNow), CancellationToken.None);
        await new BookingConfirmedHandler(manager).Handle(
            new BookingConfirmed(bookingId, listingId, guestId, hostId, "Sunny Villa", new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 15), 50000, "USD", "SF-ABC123", BaseNow), CancellationToken.None);
        await new BookingExpiredHandler(manager).Handle(
            new BookingExpired(bookingId, listingId, guestId, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 15), BaseNow), CancellationToken.None);
        await new BookingCancelledHandler(manager).Handle(
            new BookingCancelled(bookingId, listingId, guestId, hostId, "guest", 25000, "USD", "plans changed", BaseNow), CancellationToken.None);
        await new BookingCompletedHandler(manager).Handle(
            new BookingCompleted(bookingId, listingId, guestId, hostId, BaseNow), CancellationToken.None);
        await new EscrowReleasedHandler(manager).Handle(
            new EscrowReleased(paymentId, bookingId, hostId, 44000, "USD", BaseNow), CancellationToken.None);
        await new PayoutCompletedHandler(manager).Handle(
            new PayoutCompleted(Guid.NewGuid(), hostId, 44000, "USD", "po_123", BaseNow), CancellationToken.None);
        await new DisputeOpenedHandler(manager).Handle(
            new DisputeOpened(Guid.NewGuid(), bookingId, guestId, hostId, "Broken AC", BaseNow), CancellationToken.None);
        await new DisputeResolvedHandler(manager).Handle(
            new DisputeResolved(Guid.NewGuid(), bookingId, guestId, hostId, "refund_partial", 10000, "USD", BaseNow), CancellationToken.None);
        await new ReviewPublishedHandler(manager).Handle(
            new ReviewPublished(Guid.NewGuid(), bookingId, listingId, guestId, hostId, 5, BaseNow), CancellationToken.None);

        Assert.True(queue.Queued.Count >= 14);
        await realtimePusher.Received().PushAsync(
            Arg.Any<Guid>(),
            Arg.Any<NotificationResponse>(),
            Arg.Any<CancellationToken>());

        var guestList = await manager.GetNotificationsAsync(guestId, unreadOnly: true, 1, 50);
        Assert.True(guestList.IsSuccess);
        Assert.True(guestList.Value.UnreadCount >= 3);

        var firstId = guestList.Value.Data[0].Id;
        var markOne = await manager.MarkAsReadAsync(guestId, firstId);
        Assert.True(markOne.IsSuccess);

        var markAll = await manager.MarkAllAsReadAsync(guestId);
        Assert.True(markAll.IsSuccess);
        Assert.Equal(guestList.Value.UnreadCount - 1, markAll.Value);
    }

    private static (
        NotificationsManager Manager,
        NotificationDbContext Db,
        InMemoryEmailSender Sender,
        InMemoryNotificationQueue Queue,
        InMemoryUserEmailProvider EmailProvider,
        IRealtimeNotificationPusher RealtimePusher,
        IClock Clock)
        CreateManager()
    {
        var dbOptions = new DbContextOptionsBuilder<NotificationDbContext>()
            .UseInMemoryDatabase($"NotificationsUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new NotificationDbContext(dbOptions);

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var sender = new InMemoryEmailSender();
        var queue = new InMemoryNotificationQueue();
        var emailProvider = new InMemoryUserEmailProvider();
        var realtimePusher = Substitute.For<IRealtimeNotificationPusher>();

        var manager = new NotificationsManager(
            new NotificationRepository(db),
            queue,
            emailProvider,
            realtimePusher,
            clock,
            NullLogger<NotificationsManager>.Instance);

        return (manager, db, sender, queue, emailProvider, realtimePusher, clock);
    }
}
