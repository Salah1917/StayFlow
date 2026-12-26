using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StackExchange.Redis;
using StayFlow.Modules.Messaging;
using StayFlow.Modules.Messaging.Contracts;
using StayFlow.Modules.Messaging.Data;
using StayFlow.Modules.Messaging.Hubs;
using StayFlow.Modules.Messaging.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Messaging;

public sealed class MessagingModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ContactInfoMasker_masks_emails_and_phones_until_booking_is_confirmed()
    {
        const string text = "Reach me at guest@example.com or +20 100 123 4567!";

        var (masked, wasMasked) = ContactInfoMasker.MaskIfNeeded(text, hasConfirmedBooking: false);
        Assert.True(wasMasked);
        Assert.DoesNotContain("guest@example.com", masked);
        Assert.DoesNotContain("123 4567", masked);
        Assert.Contains("[email hidden]", masked);
        Assert.Contains("[phone hidden]", masked);

        var (unmasked, wasMaskedAfter) = ContactInfoMasker.MaskIfNeeded(text, hasConfirmedBooking: true);
        Assert.False(wasMaskedAfter);
        Assert.Equal(text, unmasked);
    }

    [Fact]
    public async Task Conversations_idempotent_send_rate_limit_mark_read_and_response_stats_work()
    {
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();

        var listingLookup = Substitute.For<IListingLookupProvider>();
        listingLookup.GetByIdAsync(listingId, Arg.Any<CancellationToken>())
            .Returns(new ListingLookupDto(listingId, hostId, "Villa", "villa", "UTC", true, "moderate", 4));

        var bookingSeam = Substitute.For<IMessagingBookingSeam>();
        bookingSeam.HasConfirmedBookingAsync(listingId, guestId, Arg.Any<CancellationToken>()).Returns(false);
        bookingSeam.GetLatestBookingStatusAsync(listingId, guestId, Arg.Any<CancellationToken>()).Returns("pending_payment");

        var (manager, _, publisher, clock) = CreateManager(listingLookup, bookingSeam);

        // Host messaging own listing -> 422
        var selfMsg = await manager.StartOrContinueConversationAsync(hostId, new StartConversationRequest(listingId, "Hi"));
        Assert.False(selfMsg.IsSuccess);
        Assert.Equal(ErrorType.Validation, selfMsg.Error!.Type);

        // Guest starts conversation with pre-booking email -> masked
        var started = await manager.StartOrContinueConversationAsync(
            guestId,
            new StartConversationRequest(listingId, "Hi! Email me at foo@bar.com"));
        Assert.True(started.IsSuccess);
        var convId = started.Value.Id;
        Assert.Contains("[email hidden]", started.Value.LastMessagePreview);
        Assert.Equal("pending_payment", started.Value.BookingStatus);

        // Idempotent retry on same clientMessageId returns same message without creating duplicate
        clock.UtcNow.Returns(BaseNow.AddMinutes(10));
        var msg1 = await manager.SendMessageAsync(convId, hostId, "Sure, check-in is at 3pm", "client-msg-1");
        var msg1Retry = await manager.SendMessageAsync(convId, hostId, "Sure, check-in is at 3pm", "client-msg-1");
        Assert.True(msg1.IsSuccess);
        Assert.Equal(msg1.Value.Id, msg1Retry.Value.Id);
        await publisher.Received(2).Publish(Arg.Any<MessageSent>(), Arg.Any<CancellationToken>());

        // MarkRead updates unread count
        var readCount = await manager.MarkReadAsync(convId, guestId, msg1.Value.Id);
        Assert.True(readCount.IsSuccess);
        Assert.Equal(1, readCount.Value);

        // Non-participant blocked with 403
        var outsider = await manager.GetMessagesAsync(convId, Guid.NewGuid(), null, null, 20);
        Assert.False(outsider.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, outsider.Error!.Type);

        // Host response metrics: 100% response rate, 10 minutes median
        var stats = await manager.GetHostResponseStatsAsync(hostId);
        Assert.Equal(100m, stats.ResponseRatePercent);
        Assert.Equal(10.0, stats.MedianResponseTimeMinutes);
    }

    [Fact]
    public void MessagingRateLimiter_allows_20_messages_in_10s_and_rejects_21st()
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);
        var limiter = new MessagingRateLimiter(clock);
        var userId = Guid.NewGuid();

        for (var i = 0; i < 20; i++)
        {
            Assert.True(limiter.TryAcquire(userId));
        }

        Assert.False(limiter.TryAcquire(userId));

        // After 11 seconds window slides and allows again
        clock.UtcNow.Returns(BaseNow.AddSeconds(11));
        Assert.True(limiter.TryAcquire(userId));
    }

    [Fact]
    public void AddMessagingModule_with_empty_redis_connection_uses_in_memory_signalr()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Redis"] = string.Empty
            })
            .Build();

        services.AddMessagingModule(config);

        using var provider = services.BuildServiceProvider();
        var lifetimeManager = provider.GetRequiredService<HubLifetimeManager<ChatHub>>();
        Assert.IsType<DefaultHubLifetimeManager<ChatHub>>(lifetimeManager);
    }

    [Fact]
    public void AddMessagingModule_with_redis_connection_sets_abort_on_connect_fail_false()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Redis"] = "localhost:6379"
            })
            .Build();

        services.AddMessagingModule(config);

        using var provider = services.BuildServiceProvider();
        var redisOptions = provider.GetRequiredService<IOptions<RedisOptions>>().Value;
        Assert.False(redisOptions.Configuration.AbortOnConnectFail);
        Assert.Equal(RedisChannel.Literal("stayflow:signalr:"), redisOptions.Configuration.ChannelPrefix);

        var descriptor = services.SingleOrDefault(d =>
            d.ServiceType == typeof(HubLifetimeManager<>) &&
            d.ImplementationType == typeof(RedisHubLifetimeManager<>));
        Assert.NotNull(descriptor);
    }

    private static (MessagingManager Manager, MessagingDbContext Db, IPublisher Publisher, IClock Clock) CreateManager(
        IListingLookupProvider listingLookup,
        IMessagingBookingSeam bookingSeam)
    {
        var options = new DbContextOptionsBuilder<MessagingDbContext>()
            .UseInMemoryDatabase($"MessagingUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new MessagingDbContext(options);

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var hubContext = Substitute.For<IHubContext<ChatHub>>();
        var clients = Substitute.For<IHubClients>();
        var proxy = Substitute.For<IClientProxy>();
        clients.Group(Arg.Any<string>()).Returns(proxy);
        hubContext.Clients.Returns(clients);

        var publisher = Substitute.For<IPublisher>();
        var manager = new MessagingManager(
            db,
            listingLookup,
            bookingSeam,
            new MessagingRateLimiter(clock),
            hubContext,
            publisher,
            clock,
            NullLogger<MessagingManager>.Instance);

        return (manager, db, publisher, clock);
    }
}
