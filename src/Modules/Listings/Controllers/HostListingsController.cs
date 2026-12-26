using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Listings.Authorization;
using StayFlow.Modules.Listings.Contracts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Listings.Controllers;

[Route("api/host/listings")]
[Authorize(Policy = "Host")]
public sealed class HostListingsController(
    IListingsApi listings,
    IListingLookupProvider lookup,
    IAuthorizationService authorizationService) : ListingsControllerBase
{
    [HttpPost]
    [ProducesResponseType<HostListingResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        CreateOrUpdateListingRequest request,
        CancellationToken cancellationToken)
    {
        var result = await listings.CreateListingAsync(GetUserId(), request, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProblemFor(result.Error);
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<HostListingResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyListings(
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await listings.GetHostListingsAsync(GetUserId(), page, pageSize, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<HostListingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var ownerCheck = await AuthorizeListingOwnerAsync(id, cancellationToken);
        if (ownerCheck is not null)
        {
            return ownerCheck;
        }

        var result = await listings.GetHostListingAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<HostListingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        CreateOrUpdateListingRequest request,
        CancellationToken cancellationToken)
    {
        var ownerCheck = await AuthorizeListingOwnerAsync(id, cancellationToken);
        if (ownerCheck is not null)
        {
            return ownerCheck;
        }

        var result = await listings.UpdateListingAsync(id, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("{id:guid}/amenities")]
    [ProducesResponseType<IReadOnlyList<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetAmenities(
        Guid id,
        SetListingAmenitiesRequest request,
        CancellationToken cancellationToken)
    {
        var ownerCheck = await AuthorizeListingOwnerAsync(id, cancellationToken);
        if (ownerCheck is not null)
        {
            return ownerCheck;
        }

        var result = await listings.SetListingAmenitiesAsync(id, GetUserId(), request, cancellationToken);
        return result.IsSuccess ? Ok(new { amenity_ids = result.Value }) : ProblemFor(result.Error);
    }

    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType<HostListingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        var ownerCheck = await AuthorizeListingOwnerAsync(id, cancellationToken);
        if (ownerCheck is not null)
        {
            return ownerCheck;
        }

        var result = await listings.PublishListingAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPost("{id:guid}/unpublish")]
    [ProducesResponseType<HostListingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Unpublish(Guid id, CancellationToken cancellationToken)
    {
        var ownerCheck = await AuthorizeListingOwnerAsync(id, cancellationToken);
        if (ownerCheck is not null)
        {
            return ownerCheck;
        }

        var result = await listings.UnpublishListingAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var ownerCheck = await AuthorizeListingOwnerAsync(id, cancellationToken);
        if (ownerCheck is not null)
        {
            return ownerCheck;
        }

        var result = await listings.SoftDeleteListingAsync(id, GetUserId(), cancellationToken);
        return result.IsSuccess ? NoContent() : ProblemFor(result.Error);
    }

    private async Task<IActionResult?> AuthorizeListingOwnerAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var found = await lookup.GetByIdAsync(listingId, cancellationToken);
        if (found is null)
        {
            return ProblemFor(new Error("listing_not_found", "Listing not found.", ErrorType.NotFound));
        }

        var authResult = await authorizationService.AuthorizeAsync(User, found.HostId, new ListingOwnerRequirement());
        return authResult.Succeeded ? null : Forbid();
    }
}
