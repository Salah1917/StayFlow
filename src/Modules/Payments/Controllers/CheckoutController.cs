using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Payments.Contracts;

namespace StayFlow.Modules.Payments.Controllers;

[Route("api/payments/checkout")]
[Authorize]
public sealed class CheckoutController(IPaymentsApi payments) : PaymentsControllerBase
{
    [HttpPost]
    [ProducesResponseType<CheckoutResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Checkout(
        CheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var result = await payments.CreateCheckoutAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
