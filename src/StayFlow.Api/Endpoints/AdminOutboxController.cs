using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Api.Infrastructure.Auth;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Identity;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Api.Endpoints;

[ApiController]
[Route("api/admin/outbox")]
[Authorize(Policy = AuthorizationPolicies.Admin)]
public sealed class AdminOutboxController : ControllerBase
{
    private readonly IOutboxStore _outboxStore;
    private readonly IOutboxJobScheduler _jobScheduler;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ILogger<AdminOutboxController> _logger;

    public AdminOutboxController(
        IOutboxStore outboxStore,
        IOutboxJobScheduler jobScheduler,
        ICurrentUser currentUser,
        IClock clock,
        ILogger<AdminOutboxController> logger)
    {
        _outboxStore = outboxStore;
        _jobScheduler = jobScheduler;
        _currentUser = currentUser;
        _clock = clock;
        _logger = logger;
    }

    [HttpGet("dead-lettered")]
    [ProducesResponseType(typeof(PagedResult<DeadLetteredOutboxMessageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetDeadLettered(
        [FromQuery(Name = "page")] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: ReasonPhrases.GetReasonPhrase(StatusCodes.Status422UnprocessableEntity),
                detail: "Pagination requires page >= 1 and 1 <= page_size <= 100.",
                extensions: new Dictionary<string, object?> { ["code"] = "invalid_pagination" });
        }

        var paged = await _outboxStore.GetDeadLetteredAsync(page, pageSize, cancellationToken);
        var mapped = paged.Items
            .Select(m => new DeadLetteredOutboxMessageResponse(
                m.Id,
                m.EventType,
                m.Payload,
                m.CorrelationId,
                m.RetryCount,
                m.LastError,
                m.OccurredAt,
                m.DeadLetteredAt))
            .ToArray();

        return Ok(new PagedResult<DeadLetteredOutboxMessageResponse>(
            mapped,
            paged.Page,
            paged.PageSize,
            paged.TotalCount,
            paged.TotalPages));
    }

    [HttpPost("{id:guid}/replay")]
    [ProducesResponseType(typeof(ReplayOutboxMessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Replay(Guid id, CancellationToken cancellationToken = default)
    {
        var message = await _outboxStore.GetByIdAsync(id, cancellationToken);
        if (message is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: ReasonPhrases.GetReasonPhrase(StatusCodes.Status404NotFound),
                detail: $"Outbox message '{id}' was not found.",
                extensions: new Dictionary<string, object?> { ["code"] = "outbox_message_not_found" });
        }

        var now = _clock.UtcNow;
        var replayResult = message.Replay(now);
        if (!replayResult.IsSuccess)
        {
            var error = replayResult.Error!;
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: ReasonPhrases.GetReasonPhrase(StatusCodes.Status409Conflict),
                detail: error.Description,
                extensions: new Dictionary<string, object?> { ["code"] = error.Code });
        }

        await _outboxStore.SaveChangesAsync(cancellationToken);
        var jobId = _jobScheduler.EnqueueProcessMessage(message.Id);

        _logger.LogInformation(
            "Admin {AdminUserId} replayed dead-lettered outbox message {OutboxMessageId} of type {EventType} as job {JobId} at {ReplayedAt}",
            _currentUser.UserId,
            message.Id,
            message.EventType,
            jobId,
            now);

        return Ok(new ReplayOutboxMessageResponse(
            message.Id,
            "pending",
            jobId,
            now));
    }
}

public sealed record DeadLetteredOutboxMessageResponse(
    Guid Id,
    string EventType,
    string Payload,
    string? CorrelationId,
    int RetryCount,
    string? LastError,
    DateTimeOffset OccurredAt,
    DateTimeOffset? DeadLetteredAt);

public sealed record ReplayOutboxMessageResponse(
    Guid Id,
    string Status,
    string JobId,
    DateTimeOffset ReplayedAt);
