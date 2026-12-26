using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace StayFlow.Modules.Listings.Authorization;

public sealed class ListingOwnerRequirement : IAuthorizationRequirement;

/// <summary>
/// Enforces that the current authenticated user owns the target listing.
/// </summary>
public sealed class ListingOwnerAuthorizationHandler : AuthorizationHandler<ListingOwnerRequirement, Guid>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ListingOwnerRequirement requirement,
        Guid listingHostId)
    {
        var raw = context.User.FindFirstValue("user_id")
            ?? context.User.FindFirstValue("sub")
            ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (Guid.TryParse(raw, out var userId) && userId != Guid.Empty && userId == listingHostId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
