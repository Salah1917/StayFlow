using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Messaging.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Messaging.Controllers;

[Route("api/conversations")]
[ApiController]
[Authorize]
public sealed class ConversationsController(IMessagingApi messaging) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<ConversationSummaryResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> StartConversation(
        StartConversationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await messaging.StartOrContinueConversationAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ConversationSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListConversations(CancellationToken cancellationToken)
    {
        var result = await messaging.GetConversationsAsync(GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("{id:guid}/messages")]
    [ProducesResponseType<IReadOnlyList<ChatMessageResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMessages(
        Guid id,
        [FromQuery] Guid? before,
        [FromQuery] Guid? after,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await messaging.GetMessagesAsync(id, GetUserId(), before, after, limit, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    private Guid GetUserId()
    {
        var raw = User.FindFirstValue("user_id")
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : throw new UnauthorizedAccessException();
    }

    private IActionResult ProblemFor(Error? error)
    {
        if (error is null)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError);
        }

        var status = error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };

        return Problem(
            statusCode: status,
            title: ReasonPhrases.GetReasonPhrase(status),
            detail: error.Description,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
