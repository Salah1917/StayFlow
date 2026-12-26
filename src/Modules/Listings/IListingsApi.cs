using StayFlow.Modules.Listings.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Listings;

public interface IListingsApi
{
    Task<Result<HostListingResponse>> CreateListingAsync(
        Guid hostId,
        CreateOrUpdateListingRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<HostListingResponse>> UpdateListingAsync(
        Guid listingId,
        Guid hostId,
        CreateOrUpdateListingRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<HostListingResponse>>> GetHostListingsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<HostListingResponse>> GetHostListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AmenityGroupResponse>>> GetAmenitiesAsync(
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<int>>> SetListingAmenitiesAsync(
        Guid listingId,
        Guid hostId,
        SetListingAmenitiesRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<HostListingResponse>> PublishListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<HostListingResponse>> UnpublishListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<HostListingResponse>> AdminForceUnpublishListingAsync(
        Guid listingId,
        Guid adminUserId,
        string reason,
        CancellationToken cancellationToken = default);

    Task<Result> SoftDeleteListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<Result<PublicListingDetailsResponse>> GetPublicListingBySlugAsync(
        string slug,
        Guid? viewerUserId,
        bool viewerIsAdmin,
        CancellationToken cancellationToken = default);

    Task<Result> AddToWishlistAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken = default);

    Task<Result> RemoveFromWishlistAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<WishlistListingItemResponse>>> GetWishlistAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}
