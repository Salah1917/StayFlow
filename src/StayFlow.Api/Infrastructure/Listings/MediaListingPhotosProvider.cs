using StayFlow.Modules.Media;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Api.Infrastructure.Listings;

/// <summary>
/// Bridges Listings' <see cref="IListingPhotosProvider"/> seam to Media's <see cref="IMediaApi"/>.
/// </summary>
public sealed class MediaListingPhotosProvider(IMediaApi media) : IListingPhotosProvider
{
    public Task<int> GetPhotoCountAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        media.GetListingPhotoCountAsync(listingId, cancellationToken);

    public async Task<IReadOnlyList<ListingPhotoItem>> GetPhotosAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var photos = await media.GetListingPhotosAsync(listingId, cancellationToken);
        return photos.Select(p =>
        {
            var thumb = p.Variants.FirstOrDefault(v => v.Label == "thumbnail")?.Url ?? p.OriginalUrl;
            var medium = p.Variants.FirstOrDefault(v => v.Label == "medium")?.Url ?? p.OriginalUrl;
            var large = p.Variants.FirstOrDefault(v => v.Label == "large")?.Url ?? p.OriginalUrl;
            return new ListingPhotoItem(p.Id, p.SortOrder, p.IsCover, p.Caption, thumb, medium, large, p.OriginalUrl);
        }).ToArray();
    }
}
