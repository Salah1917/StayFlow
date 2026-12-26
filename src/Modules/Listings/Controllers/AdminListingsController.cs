using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Listings.Contracts;

namespace StayFlow.Modules.Listings.Controllers;

[Route("api/admin/listings")]
[Authorize(Policy = "Admin")]
public sealed class AdminListingsController(IListingsApi listings) : ListingsControllerBase
{
    [HttpPost("{id:guid}/unpublish")]
    [ProducesResponseType<HostListingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForceUnpublish(
        Guid id,
        AdminUnpublishListingRequest request,
        CancellationToken cancellationToken)
    {
        var result = await listings.AdminForceUnpublishListingAsync(
            id,
            GetUserId(),
            request?.Reason ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
