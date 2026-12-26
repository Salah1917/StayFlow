using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.UnitTests.SharedKernel;

public sealed class OutboxMessageTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_pending_message_with_zero_retries()
    {
        var id = Guid.NewGuid();
        var message = OutboxMessage.Create(id, "BookingConfirmed", "{\"booking_id\":\"1\"}", BaseTime, "corr-1");

        Assert.Equal(id, message.Id);
        Assert.Equal(OutboxMessageStatus.Pending, message.Status);
        Assert.Equal(0, message.RetryCount);
        Assert.Null(message.LastError);
        Assert.Null(message.DeadLetteredAt);
        Assert.Equal(BaseTime, message.NextRetryAt);
        Assert.Equal("corr-1", message.CorrelationId);
    }

    [Fact]
    public void RecordFailure_dead_letters_message_when_max_retries_reached()
    {
        var message = OutboxMessage.Create(Guid.NewGuid(), "PaymentSucceeded", "{}", BaseTime);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var result = message.RecordFailure($"Error #{attempt}", BaseTime.AddMinutes(attempt), maxRetries: 5);
            Assert.True(result.IsSuccess);
            Assert.False(result.Value);
            Assert.Equal(OutboxMessageStatus.Pending, message.Status);
            Assert.Equal(attempt, message.RetryCount);
            Assert.NotNull(message.NextRetryAt);
        }

        var deadLetterResult = message.RecordFailure("Final error", BaseTime.AddMinutes(5), maxRetries: 5);
        Assert.True(deadLetterResult.IsSuccess);
        Assert.True(deadLetterResult.Value);
        Assert.Equal(OutboxMessageStatus.DeadLettered, message.Status);
        Assert.Equal(5, message.RetryCount);
        Assert.Equal("Final error", message.LastError);
        Assert.Equal(BaseTime.AddMinutes(5), message.DeadLetteredAt);
        Assert.Null(message.NextRetryAt);
    }

    [Fact]
    public void Replay_resets_dead_lettered_message_to_pending()
    {
        var message = OutboxMessage.Create(Guid.NewGuid(), "BookingConfirmed", "{}", BaseTime);
        message.RecordFailure("boom", BaseTime.AddMinutes(1), maxRetries: 1);

        Assert.Equal(OutboxMessageStatus.DeadLettered, message.Status);

        var replayTime = BaseTime.AddMinutes(10);
        var replayResult = message.Replay(replayTime);

        Assert.True(replayResult.IsSuccess);
        Assert.Equal(OutboxMessageStatus.Pending, message.Status);
        Assert.Equal(0, message.RetryCount);
        Assert.Null(message.LastError);
        Assert.Null(message.DeadLetteredAt);
        Assert.Equal(replayTime, message.NextRetryAt);
    }

    [Fact]
    public void Replay_fails_with_conflict_when_message_is_not_dead_lettered()
    {
        var message = OutboxMessage.Create(Guid.NewGuid(), "BookingConfirmed", "{}", BaseTime);

        var pendingReplay = message.Replay(BaseTime.AddMinutes(1));
        Assert.False(pendingReplay.IsSuccess);
        Assert.Equal(ErrorType.Conflict, pendingReplay.Error!.Type);

        message.MarkProcessed(BaseTime.AddMinutes(2));
        var processedReplay = message.Replay(BaseTime.AddMinutes(3));
        Assert.False(processedReplay.IsSuccess);
        Assert.Equal(ErrorType.Conflict, processedReplay.Error!.Type);
    }

    [Fact]
    public void MarkProcessed_is_idempotent_and_rejects_dead_lettered_message()
    {
        var message = OutboxMessage.Create(Guid.NewGuid(), "BookingConfirmed", "{}", BaseTime);
        Assert.True(message.MarkProcessed(BaseTime.AddSeconds(5)).IsSuccess);
        Assert.True(message.MarkProcessed(BaseTime.AddSeconds(6)).IsSuccess);

        var deadLettered = OutboxMessage.Create(Guid.NewGuid(), "BookingConfirmed", "{}", BaseTime);
        deadLettered.RecordFailure("err", BaseTime.AddSeconds(1), maxRetries: 1);
        var result = deadLettered.MarkProcessed(BaseTime.AddSeconds(2));

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
    }
}
