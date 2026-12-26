using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.SharedKernel;

public sealed class OutboxProcessorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProcessPendingBatchAsync_publishes_notification_and_marks_processed()
    {
        var serializer = new SystemTextOutboxEventSerializer();
        var evt = new TestOutboxEvent(Guid.NewGuid(), "confirmed");
        var message = OutboxMessage.Create(
            Guid.NewGuid(),
            typeof(TestOutboxEvent).AssemblyQualifiedName!,
            serializer.Serialize(evt),
            Now.AddMinutes(-1),
            correlationId: "req-123");

        var store = Substitute.For<IOutboxStore>();
        store.GetPendingBatchAsync(50, Now, Arg.Any<CancellationToken>())
            .Returns([message]);

        var publisher = Substitute.For<IPublisher>();
        var correlationContext = new CorrelationContext();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);

        var processor = new OutboxProcessor(
            store,
            serializer,
            publisher,
            correlationContext,
            clock,
            Options.Create(new OutboxOptions { MaxRetries = 5, BatchSize = 50 }),
            NullLogger<OutboxProcessor>.Instance);

        await processor.ProcessPendingBatchAsync();

        await publisher.Received(1).Publish(
            Arg.Is<TestOutboxEvent>(e => e.EntityId == evt.EntityId && e.Action == "confirmed"),
            Arg.Any<CancellationToken>());
        Assert.Equal(OutboxMessageStatus.Processed, message.Status);
        Assert.Equal(Now, message.ProcessedAt);
        await store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Assert.Null(correlationContext.CorrelationId);
    }

    [Fact]
    public async Task ProcessMessageAsync_dead_letters_after_reaching_max_retries()
    {
        var serializer = new SystemTextOutboxEventSerializer();
        var evt = new TestOutboxEvent(Guid.NewGuid(), "fail");
        var message = OutboxMessage.Create(
            Guid.NewGuid(),
            typeof(TestOutboxEvent).AssemblyQualifiedName!,
            serializer.Serialize(evt),
            Now.AddMinutes(-10));

        // Simulate 4 prior failures so the 5th triggers dead-lettering
        for (var i = 0; i < 4; i++)
        {
            message.RecordFailure($"prior error {i + 1}", Now.AddMinutes(-5 + i), maxRetries: 5);
        }

        var store = Substitute.For<IOutboxStore>();
        store.GetByIdAsync(message.Id, Arg.Any<CancellationToken>()).Returns(message);

        var publisher = Substitute.For<IPublisher>();
        publisher.Publish(Arg.Any<TestOutboxEvent>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("downstream timeout"));

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);

        var processor = new OutboxProcessor(
            store,
            serializer,
            publisher,
            new CorrelationContext(),
            clock,
            Options.Create(new OutboxOptions { MaxRetries = 5, BatchSize = 50 }),
            NullLogger<OutboxProcessor>.Instance);

        await processor.ProcessMessageAsync(message.Id);

        Assert.Equal(OutboxMessageStatus.DeadLettered, message.Status);
        Assert.Equal(5, message.RetryCount);
        Assert.Equal(Now, message.DeadLetteredAt);
        Assert.Contains("downstream timeout", message.LastError);
        await store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    public sealed record TestOutboxEvent(Guid EntityId, string Action) : INotification;
}
