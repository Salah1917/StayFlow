using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Idempotency;

namespace StayFlow.Modules.Booking.Controllers;

[Route("api/bookings")]
[ApiController]
[Authorize]
public sealed class BookingsController(IBookingApi booking) : ControllerBase
{
    [HttpPost("quote")]
    [ProducesResponseType<BookingQuoteResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Quote(
        BookingQuoteRequest request,
        CancellationToken cancellationToken)
    {
        var result = await booking.QuoteAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost]
    [RequiresIdempotency]
    [EnableRateLimiting("booking")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        CreateBookingRequest request,
        CancellationToken cancellationToken)
    {
        var result = await booking.CreateBookingAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpGet("me")]
    [ProducesResponseType<PagedResult<TripSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyTrips(
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await booking.GetGuestTripsAsync(GetUserId(), status, page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<BookingDetailsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await booking.GetBookingDetailsAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("{id:guid}/listing-access")]
    [ProducesResponseType<ListingAccessResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetListingAccess(Guid id, CancellationToken cancellationToken)
    {
        var result = await booking.GetListingAccessAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("{id:guid}/cancellation-preview")]
    [ProducesResponseType<CancellationPreviewResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCancellationPreview(Guid id, CancellationToken cancellationToken)
    {
        var result = await booking.GetCancellationPreviewAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(
        Guid id,
        CancelBookingRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await booking.CancelBookingAsync(
            id,
            GetUserId(),
            request ?? new CancelBookingRequest(null),
            cancellationToken);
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
