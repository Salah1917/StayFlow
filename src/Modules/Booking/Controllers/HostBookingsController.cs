using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Booking.Controllers;

[Route("api/host")]
[ApiController]
[Authorize(Policy = "Host")]
public sealed class HostBookingsController(IBookingApi booking) : ControllerBase
{
    [HttpGet("reservations")]
    [ProducesResponseType<PagedResult<HostReservationSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReservations(
        [FromQuery(Name = "listing_id")] Guid? listingId,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await booking.GetHostReservationsAsync(GetUserId(), listingId, status, page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("bookings/{id:guid}/accept")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Accept(Guid id, CancellationToken cancellationToken)
    {
        var result = await booking.AcceptBookingRequestAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("bookings/{id:guid}/decline")]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Decline(
        Guid id,
        CancelBookingRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await booking.DeclineBookingRequestAsync(id, GetUserId(), request?.Reason, cancellationToken);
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
