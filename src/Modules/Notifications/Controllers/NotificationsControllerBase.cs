using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Notifications.Controllers;

[ApiController]
[Authorize]
public abstract class NotificationsControllerBase : ControllerBase
{
    protected Guid GetUserId()
    {
        var value = User.FindFirstValue("user_id")
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        return Guid.TryParse(value, out var userId) ? userId : Guid.Empty;
    }

    protected IActionResult ProblemFor(Error? error) =>
        error is null
            ? Problem(statusCode: StatusCodes.Status500InternalServerError)
            : Problem(
                statusCode: MapStatus(error.Type),
                title: ReasonPhrases.GetReasonPhrase(MapStatus(error.Type)),
                detail: error.Description,
                extensions: Extensions(error));

    private static Dictionary<string, object?> Extensions(Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        if (error.Metadata is not null)
        {
            foreach (var entry in error.Metadata)
            {
                extensions[entry.Key] = entry.Value;
            }
        }
        return extensions;
    }

    private static int MapStatus(ErrorType type) => type switch
    {
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Validation => StatusCodes.Status422UnprocessableEntity,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.PaymentRequired => StatusCodes.Status402PaymentRequired,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        _ => StatusCodes.Status500InternalServerError
    };
}
