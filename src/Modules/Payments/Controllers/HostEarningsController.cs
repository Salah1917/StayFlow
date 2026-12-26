using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Payments.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Payments.Controllers;

[Route("api/host")]
[Authorize(Policy = "Host")]
public sealed class HostEarningsController(IPaymentsApi payments) : PaymentsControllerBase
{
    [HttpGet("earnings")]
    [ProducesResponseType<HostEarningsSummaryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEarnings(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var result = await payments.GetHostEarningsAsync(GetUserId(), from, to, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("earnings/transactions")]
    [ProducesResponseType<PagedResult<HostEarningsTransactionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await payments.GetHostTransactionsAsync(GetUserId(), page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("payouts")]
    [ProducesResponseType<PagedResult<HostPayoutResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPayouts(
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await payments.GetHostPayoutsAsync(GetUserId(), page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
