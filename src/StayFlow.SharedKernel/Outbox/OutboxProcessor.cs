using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Context;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Time;

namespace StayFlow.SharedKernel.Outbox;

/// <summary>
/// Dispatches pending outbox messages via MediatR, tracks retries, and moves
/// poisoned messages to dead-lettered status after exceeding <see cref="OutboxOptions.MaxRetries"/>.
/// </summary>
public sealed class OutboxProcessor
{
    public static readonly ActivitySource ActivitySource = new("StayFlow.Outbox");

    private readonly IOutboxStore _store;
    private readonly IOutboxEventSerializer _serializer;
    private readonly IPublisher _publisher;
    private readonly ICorrelationContext _correlationContext;
    private readonly IClock _clock;
    private readonly IOptions<OutboxOptions> _options;
    private readonly ILogger<OutboxProcessor> _logger;

    public OutboxProcessor(
        IOutboxStore store,
        IOutboxEventSerializer serializer,
        IPublisher publisher,
        ICorrelationContext correlationContext,
        IClock clock,
        IOptions<OutboxOptions> options,
        ILogger<OutboxProcessor> logger)
    {
        _store = store;
        _serializer = serializer;
        _publisher = publisher;
        _correlationContext = correlationContext;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async Task ProcessPendingBatchAsync(CancellationToken cancellationToken = default)
    {
        var batchSize = Math.Max(1, _options.Value.BatchSize);
        var messages = await _store.GetPendingBatchAsync(batchSize, _clock.UtcNow, cancellationToken);

        if (messages.Count == 0)
        {
            _logger.LogDebug("Outbox batch scan found no pending messages");
            return;
        }

        _logger.LogInformation("Starting outbox batch processing for {BatchCount} pending message(s)", messages.Count);

        foreach (var message in messages)
        {
            await ProcessMessageEntityAsync(message, cancellationToken);
        }

        await _store.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Completed outbox batch processing for {BatchCount} message(s)", messages.Count);
    }

    public async Task ProcessMessageAsync(Guid outboxMessageId, CancellationToken cancellationToken = default)
    {
        var message = await _store.GetByIdAsync(outboxMessageId, cancellationToken);
        if (message is null || message.Status != OutboxMessageStatus.Pending)
        {
            return;
        }

        await ProcessMessageEntityAsync(message, cancellationToken);
        await _store.SaveChangesAsync(cancellationToken);
    }

    private async Task ProcessMessageEntityAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ActivityContext.TryParse(message.TraceParent, message.TraceState, out var parentContext);
        using var activity = ActivitySource.StartActivity(
            $"outbox.process {message.EventType}",
            ActivityKind.Consumer,
            parentContext);

        activity?.SetTag("outbox.message_id", message.Id.ToString());
        activity?.SetTag("outbox.event_type", message.EventType);

        var previousCorrelationId = _correlationContext.CorrelationId;
        if (!string.IsNullOrWhiteSpace(message.CorrelationId))
        {
            _correlationContext.SetCorrelationId(message.CorrelationId);
        }

        using var logScope = !string.IsNullOrWhiteSpace(message.CorrelationId)
            ? LogContext.PushProperty("CorrelationId", message.CorrelationId)
            : null;

        try
        {
            var domainEvent = _serializer.Deserialize(message.EventType, message.Payload)
                ?? throw new InvalidOperationException($"Deserialized outbox payload for '{message.EventType}' was null.");

            if (domainEvent is INotification notification)
            {
                await _publisher.Publish(notification, cancellationToken);
            }
            else
            {
                await _publisher.Publish(domainEvent, cancellationToken);
            }

            message.MarkProcessed(_clock.UtcNow);
            _logger.LogInformation(
                "Processed outbox message {OutboxMessageId} of type {EventType}",
                message.Id,
                message.EventType);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            var maxRetries = Math.Max(1, _options.Value.MaxRetries);
            var failureResult = message.RecordFailure(ex.ToString(), _clock.UtcNow, maxRetries);

            if (failureResult.IsSuccess && failureResult.Value)
            {
                _logger.LogError(
                    ex,
                    "Outbox message {OutboxMessageId} of type {EventType} exceeded max retries ({MaxRetries}) and was moved to dead-lettered status",
                    message.Id,
                    message.EventType,
                    maxRetries);
            }
            else
            {
                _logger.LogWarning(
                    ex,
                    "Failed processing outbox message {OutboxMessageId} of type {EventType} (attempt {RetryCount}/{MaxRetries})",
                    message.Id,
                    message.EventType,
                    message.RetryCount,
                    maxRetries);
            }
        }
        finally
        {
            if (previousCorrelationId is null)
            {
                _correlationContext.Clear();
            }
            else
            {
                _correlationContext.SetCorrelationId(previousCorrelationId);
            }
        }
    }
}
