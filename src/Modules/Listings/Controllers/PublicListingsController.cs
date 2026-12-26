using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Listings.Contracts;

namespace StayFlow.Modules.Listings.Controllers;

[Route("api")]
public sealed class PublicListingsController(IListingsApi listings) : ListingsControllerBase
{
    [HttpGet("amenities")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<AmenityGroupResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAmenities(CancellationToken cancellationToken)
    {
        var result = await listings.GetAmenitiesAsync(cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("listings/{slug}")]
    [AllowAnonymous]
    [ProducesResponseType<PublicListingDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBySlug(string slug, CancellationToken cancellationToken)
    {
        var viewerId = TryGetUserId(out var id) ? id : (Guid?)null;
        var result = await listings.GetPublicListingBySlugAsync(slug, viewerId, IsAdmin(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
