using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Api.Endpoints;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Identity;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Api;

public sealed class AdminOutboxControllerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 17, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetDeadLettered_returns_422_on_invalid_pagination()
    {
        var controller = CreateController(
            Substitute.For<IOutboxStore>(),
            Substitute.For<IOutboxJobScheduler>());

        var badPage = await controller.GetDeadLettered(page: 0, pageSize: 20);
        var badPageObject = Assert.IsType<ObjectResult>(badPage);
        Assert.Equal(StatusCodes.Status422UnprocessableEntity, badPageObject.StatusCode);

        var badSize = await controller.GetDeadLettered(page: 1, pageSize: 101);
        var badSizeObject = Assert.IsType<ObjectResult>(badSize);
        Assert.Equal(StatusCodes.Status422UnprocessableEntity, badSizeObject.StatusCode);
    }

    [Fact]
    public async Task GetDeadLettered_returns_paged_items()
    {
        var msg = OutboxMessage.Create(Guid.NewGuid(), "PaymentSucceeded", "{}", Now.AddMinutes(-5));
        msg.RecordFailure("fatal", Now.AddMinutes(-1), maxRetries: 1);

        var store = Substitute.For<IOutboxStore>();
        store.GetDeadLetteredAsync(1, 20, Arg.Any<CancellationToken>())
            .Returns(new PagedResult<OutboxMessage>([msg], 1, 20, 1, 1));

        var controller = CreateController(store, Substitute.For<IOutboxJobScheduler>());

        var result = await controller.GetDeadLettered(1, 20);

        var ok = Assert.IsType<OkObjectResult>(result);
        var payload = Assert.IsType<PagedResult<DeadLetteredOutboxMessageResponse>>(ok.Value);
        var item = Assert.Single(payload.Items);
        Assert.Equal(msg.Id, item.Id);
        Assert.Equal("fatal", item.LastError);
    }

    [Fact]
    public async Task Replay_returns_404_when_message_missing()
    {
        var id = Guid.NewGuid();
        var store = Substitute.For<IOutboxStore>();
        store.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((OutboxMessage?)null);

        var controller = CreateController(store, Substitute.For<IOutboxJobScheduler>());

        var result = await controller.Replay(id);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
    }

    [Fact]
    public async Task Replay_returns_409_when_message_is_not_dead_lettered()
    {
        var msg = OutboxMessage.Create(Guid.NewGuid(), "BookingConfirmed", "{}", Now);
        var store = Substitute.For<IOutboxStore>();
        store.GetByIdAsync(msg.Id, Arg.Any<CancellationToken>()).Returns(msg);

        var controller = CreateController(store, Substitute.For<IOutboxJobScheduler>());

        var result = await controller.Replay(msg.Id);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status409Conflict, objectResult.StatusCode);
    }

    [Fact]
    public async Task Replay_resets_dead_lettered_message_and_enqueues_job()
    {
        var msg = OutboxMessage.Create(Guid.NewGuid(), "BookingConfirmed", "{}", Now.AddMinutes(-5));
        msg.RecordFailure("err", Now.AddMinutes(-1), maxRetries: 1);

        var store = Substitute.For<IOutboxStore>();
        store.GetByIdAsync(msg.Id, Arg.Any<CancellationToken>()).Returns(msg);

        var scheduler = Substitute.For<IOutboxJobScheduler>();
        scheduler.EnqueueProcessMessage(msg.Id).Returns("job-42");

        var controller = CreateController(store, scheduler);

        var result = await controller.Replay(msg.Id);

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ReplayOutboxMessageResponse>(ok.Value);
        Assert.Equal(msg.Id, response.Id);
        Assert.Equal("pending", response.Status);
        Assert.Equal("job-42", response.JobId);
        Assert.Equal(OutboxMessageStatus.Pending, msg.Status);
        Assert.Equal(0, msg.RetryCount);
        await store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static AdminOutboxController CreateController(IOutboxStore store, IOutboxJobScheduler scheduler)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(Guid.NewGuid());

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);

        return new AdminOutboxController(
            store,
            scheduler,
            user,
            clock,
            NullLogger<AdminOutboxController>.Instance);
    }
}
