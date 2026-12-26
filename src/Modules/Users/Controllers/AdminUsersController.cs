using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Users.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Users.Controllers;

[Route("api/admin")]
[Authorize(Policy = "Admin")]
public sealed class AdminUsersController(IUsersApi users) : UsersControllerBase
{
    [HttpGet("users")]
    [ProducesResponseType<PagedResult<AdminUserResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] string? role,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await users.GetAdminUsersAsync(role, status, search, page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("users/{id:guid}/status")]
    [ProducesResponseType<AdminUserResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await users.UpdateUserStatusAsync(id, request, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("verifications/{id:guid}")]
    [ProducesResponseType<VerificationResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DecideVerification(
        Guid id,
        DecideVerificationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await users.DecideVerificationAsync(id, request, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
