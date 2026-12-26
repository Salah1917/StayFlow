using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Listings.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Listings.Controllers;

[Route("api/wishlists")]
[Authorize]
public sealed class WishlistsController(IListingsApi listings) : ListingsControllerBase
{
    [HttpPost("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Add(Guid listingId, CancellationToken cancellationToken)
    {
        var result = await listings.AddToWishlistAsync(GetUserId(), listingId, cancellationToken);
        return result.IsSuccess ? NoContent() : ProblemFor(result.Error);
    }

    [HttpDelete("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid listingId, CancellationToken cancellationToken)
    {
        var result = await listings.RemoveFromWishlistAsync(GetUserId(), listingId, cancellationToken);
        return result.IsSuccess ? NoContent() : ProblemFor(result.Error);
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<WishlistListingItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await listings.GetWishlistAsync(GetUserId(), page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
