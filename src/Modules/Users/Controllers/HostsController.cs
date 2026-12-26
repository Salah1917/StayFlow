using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Users.Contracts;

namespace StayFlow.Modules.Users.Controllers;

[Route("api/hosts")]
public sealed class HostsController(IUsersApi users) : UsersControllerBase
{
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<PublicHostProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetHost(Guid id, CancellationToken cancellationToken)
    {
        var result = await users.GetHostAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("me")]
    [Authorize(Policy = "Host")]
    [ProducesResponseType<HostProfileDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UpdateMyHostProfile(
        UpdateHostProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await users.UpdateMyHostProfileAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("me/payout-method")]
    [Authorize(Policy = "Host")]
    [ProducesResponseType<PayoutMethodResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UpdatePayoutMethod(
        UpdatePayoutMethodRequest request,
        CancellationToken cancellationToken)
    {
        var result = await users.UpdateMyPayoutMethodAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
