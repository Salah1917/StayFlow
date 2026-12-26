using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Booking.Controllers;

[Route("api/host/listings/{listingId:guid}")]
[ApiController]
[Authorize(Policy = "Host")]
public sealed class HostCalendarController(IBookingApi booking, IClock clock) : ControllerBase
{
    [HttpGet("calendar")]
    [ProducesResponseType<IReadOnlyList<CalendarDayResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCalendar(
        Guid listingId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var fromDate = from ?? today;
        var toDate = to ?? fromDate.AddDays(30);

        var result = await booking.GetHostCalendarAsync(listingId, GetUserId(), fromDate, toDate, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("blocks")]
    [ProducesResponseType<HostBlockResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateBlock(
        Guid listingId,
        CreateHostBlockRequest request,
        CancellationToken cancellationToken)
    {
        var result = await booking.CreateHostBlockAsync(listingId, GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpDelete("blocks/{blockId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteBlock(
        Guid listingId,
        Guid blockId,
        CancellationToken cancellationToken)
    {
        var result = await booking.DeleteHostBlockAsync(listingId, blockId, GetUserId(), cancellationToken);
        return result.IsSuccess ? NoContent() : ProblemFor(result.Error);
    }

    [HttpGet("pricing")]
    [ProducesResponseType<ListingPricingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPricing(Guid listingId, CancellationToken cancellationToken)
    {
        var result = await booking.GetPricingAsync(listingId, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("pricing")]
    [ProducesResponseType<ListingPricingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertPricing(
        Guid listingId,
        UpsertListingPricingRequest request,
        CancellationToken cancellationToken)
    {
        var result = await booking.UpsertPricingAsync(listingId, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("booking-settings")]
    [ProducesResponseType<BookingSettingsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertBookingSettings(
        Guid listingId,
        UpsertBookingSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await booking.UpsertBookingSettingsAsync(listingId, GetUserId(), request, cancellationToken);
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
