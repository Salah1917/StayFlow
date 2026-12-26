using StayFlow.Modules.Media.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Media;

/// <summary>
/// Public facade for the Media module.
/// </summary>
public interface IMediaApi
{
    Task<Result<ImageResponse>> AddImageAsync(
        Guid ownerId,
        string kind,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default);

    Task<Result<ListingPhotoResponse>> AddListingPhotoAsync(
        Guid listingId,
        Guid hostId,
        string fileName,
        string contentType,
        byte[] content,
        string? caption = null,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ListingPhotoResponse>>> ReorderListingPhotosAsync(
        Guid listingId,
        Guid hostId,
        ReorderListingPhotosRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ListingPhotoResponse>> UpdateListingPhotoAsync(
        Guid listingId,
        Guid photoId,
        Guid hostId,
        UpdateListingPhotoRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteListingPhotoAsync(
        Guid listingId,
        Guid photoId,
        Guid hostId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ListingPhotoResponse>> GetListingPhotosAsync(
        Guid listingId,
        CancellationToken cancellationToken = default);

    Task<int> GetListingPhotoCountAsync(
        Guid listingId,
        CancellationToken cancellationToken = default);
}
