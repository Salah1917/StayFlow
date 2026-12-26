using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Reviews.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Reviews.Controllers;

[ApiController]
public sealed class ReviewsController(IReviewsApi reviews) : ControllerBase
{
    [HttpPost("api/bookings/{bookingId:guid}/reviews")]
    [Authorize]
    [ProducesResponseType<ReviewResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Submit(
        Guid bookingId,
        SubmitReviewRequest request,
        CancellationToken cancellationToken)
    {
        var result = await reviews.SubmitReviewAsync(bookingId, GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpGet("api/listings/{listingId:guid}/reviews")]
    [AllowAnonymous]
    [ProducesResponseType<ListingReviewsPageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetListingReviews(
        Guid listingId,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await reviews.GetListingReviewsAsync(listingId, page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("api/hosts/{hostId:guid}/reviews")]
    [AllowAnonymous]
    [ProducesResponseType<PagedResult<ReviewResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHostReviews(
        Guid hostId,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await reviews.GetHostReviewsAsync(hostId, page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("api/reviews/{reviewId:guid}/response")]
    [Authorize(Policy = "Host")]
    [ProducesResponseType<ReviewResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Respond(
        Guid reviewId,
        HostReviewResponseRequest request,
        CancellationToken cancellationToken)
    {
        var result = await reviews.AddHostResponseAsync(reviewId, GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpPost("api/reviews/{reviewId:guid}/report")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<IActionResult> Report(
        Guid reviewId,
        ReportReviewRequest request,
        CancellationToken cancellationToken)
    {
        var result = await reviews.ReportReviewAsync(reviewId, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created) : ProblemFor(result.Error);
    }

    [HttpPut("api/admin/reviews/{reviewId:guid}/status")]
    [Authorize(Policy = "Admin")]
    [ProducesResponseType<ReviewResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Moderate(
        Guid reviewId,
        ModerateReviewStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await reviews.ModerateReviewAsync(reviewId, GetUserId(), request, cancellationToken);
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
