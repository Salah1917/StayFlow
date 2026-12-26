using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Users.Contracts;

namespace StayFlow.Modules.Users.Controllers;

[Route("api/users/me")]
[Authorize]
public sealed class MeController(IUsersApi users) : UsersControllerBase
{
    [HttpGet]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await users.GetMyProfileAsync(GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateMe(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var result = await users.UpdateMyProfileAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("verification")]
    [ProducesResponseType<VerificationResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> SubmitVerification(
        SubmitVerificationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await users.SubmitVerificationAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status202Accepted, result.Value)
            : ProblemFor(result.Error);
    }
}
