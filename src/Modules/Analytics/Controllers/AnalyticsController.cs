using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Analytics.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Analytics.Controllers;

[ApiController]
public sealed class AnalyticsController(IAnalyticsApi analytics) : ControllerBase
{
    [HttpGet("api/host/analytics/overview")]
    [Authorize(Policy = "Host")]
    [ProducesResponseType<HostAnalyticsOverviewResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHostOverview(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var result = await analytics.GetHostOverviewAsync(GetUserId(), from, to, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("api/host/listings/{listingId:guid}/analytics")]
    [Authorize(Policy = "Host")]
    [ProducesResponseType<HostListingAnalyticsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetListingAnalytics(
        Guid listingId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var result = await analytics.GetListingAnalyticsAsync(GetUserId(), listingId, from, to, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("api/admin/analytics")]
    [Authorize(Policy = "Admin")]
    [ProducesResponseType<AdminPlatformAnalyticsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdminAnalytics(CancellationToken cancellationToken)
    {
        var result = await analytics.GetAdminAnalyticsAsync(cancellationToken);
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
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError
        };

        return Problem(
            statusCode: status,
            title: ReasonPhrases.GetReasonPhrase(status),
            detail: error.Description,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
