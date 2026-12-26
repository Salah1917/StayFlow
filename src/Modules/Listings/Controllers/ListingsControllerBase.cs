using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Listings.Controllers;

[ApiController]
public abstract class ListingsControllerBase : ControllerBase
{
    protected bool TryGetUserId(out Guid userId)
    {
        var raw = User.FindFirstValue("user_id")
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out userId);
    }

    protected Guid GetUserId() =>
        TryGetUserId(out var id) ? id : throw new UnauthorizedAccessException();

    protected bool IsAdmin() =>
        User.HasClaim("role", "admin") || User.IsInRole("admin");

    protected IActionResult ProblemFor(Error? error)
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

        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        if (error.Metadata is not null)
        {
            foreach (var entry in error.Metadata)
            {
                extensions[entry.Key] = entry.Value;
            }
        }

        return Problem(
            statusCode: status,
            title: ReasonPhrases.GetReasonPhrase(status),
            detail: error.Description,
            extensions: extensions);
    }
}
