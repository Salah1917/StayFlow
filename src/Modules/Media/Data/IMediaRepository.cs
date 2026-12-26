using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Media.Domain;

namespace StayFlow.Modules.Media.Data;

public interface IMediaRepository
{
    Task AddImageAsync(ImageAsset image, CancellationToken cancellationToken = default);

    Task AddListingPhotoAsync(ListingPhoto photo, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ListingPhoto>> GetListingPhotosAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<ListingPhoto?> FindListingPhotoAsync(Guid listingId, Guid photoId, CancellationToken cancellationToken = default);

    Task<int> CountListingPhotosAsync(Guid listingId, CancellationToken cancellationToken = default);

    void RemoveListingPhoto(ListingPhoto photo);

    void RemoveImage(ImageAsset image);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class MediaRepository(MediaDbContext db) : IMediaRepository
{
    public async Task AddImageAsync(ImageAsset image, CancellationToken cancellationToken = default)
    {
        await db.Images.AddAsync(image, cancellationToken);
    }

    public async Task AddListingPhotoAsync(ListingPhoto photo, CancellationToken cancellationToken = default)
    {
        await db.ListingPhotos.AddAsync(photo, cancellationToken);
    }

    public async Task<IReadOnlyList<ListingPhoto>> GetListingPhotosAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        return await db.ListingPhotos
            .Include(p => p.ImageAsset)
            .ThenInclude(a => a.Variants)
            .Where(p => p.ListingId == listingId)
            .OrderBy(p => p.SortOrder)
            .ThenBy(p => p.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<ListingPhoto?> FindListingPhotoAsync(
        Guid listingId,
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        return db.ListingPhotos
            .Include(p => p.ImageAsset)
            .ThenInclude(a => a.Variants)
            .FirstOrDefaultAsync(p => p.ListingId == listingId && p.Id == photoId, cancellationToken);
    }

    public Task<int> CountListingPhotosAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        db.ListingPhotos.CountAsync(p => p.ListingId == listingId, cancellationToken);

    public void RemoveListingPhoto(ListingPhoto photo) => db.ListingPhotos.Remove(photo);

    public void RemoveImage(ImageAsset image) => db.Images.Remove(image);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);
}
