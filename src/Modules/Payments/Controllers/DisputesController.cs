using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Payments.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Payments.Controllers;

public sealed class DisputesController(IPaymentsApi payments) : PaymentsControllerBase
{
    [HttpPost("api/bookings/{bookingId:guid}/report-issue")]
    [Authorize]
    [ProducesResponseType<DisputeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ReportIssue(
        Guid bookingId,
        ReportIssueRequest request,
        CancellationToken cancellationToken)
    {
        var result = await payments.ReportIssueAsync(bookingId, GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpGet("api/admin/disputes")]
    [Authorize(Policy = "Admin")]
    [ProducesResponseType<PagedResult<DisputeResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdminDisputes(
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await payments.GetAdminDisputesAsync(status, page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("api/admin/disputes/{disputeId:guid}/resolve")]
    [Authorize(Policy = "Admin")]
    [ProducesResponseType<DisputeResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resolve(
        Guid disputeId,
        ResolveDisputeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await payments.ResolveDisputeAsync(disputeId, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
