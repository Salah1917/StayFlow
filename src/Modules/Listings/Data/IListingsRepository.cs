using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Listings.Domain;

namespace StayFlow.Modules.Listings.Data;

public interface IListingsRepository
{
    Task<Listing?> FindByIdAsync(Guid id, bool includeAmenities = false, CancellationToken cancellationToken = default);

    Task<Listing?> FindBySlugAsync(string slug, bool includeAmenities = false, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Listing> Items, int TotalCount)> GetByHostAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Listing>> GetPublishedByHostAsync(Guid hostId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Amenity>> GetAllAmenitiesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlySet<int>> GetExistingAmenityIdsAsync(IEnumerable<int> ids, CancellationToken cancellationToken = default);

    Task<WishlistItem?> FindWishlistItemAsync(Guid userId, Guid listingId, CancellationToken cancellationToken = default);

    Task<bool> IsWishlistedAsync(Guid userId, Guid listingId, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<(WishlistItem Item, Listing? Listing)> Items, int TotalCount)> GetWishlistAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task AddListingAsync(Listing listing, CancellationToken cancellationToken = default);

    Task AddWishlistItemAsync(WishlistItem item, CancellationToken cancellationToken = default);

    void RemoveWishlistItem(WishlistItem item);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class ListingsRepository(ListingsDbContext db) : IListingsRepository
{
    public Task<Listing?> FindByIdAsync(
        Guid id,
        bool includeAmenities = false,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Listing> query = db.Listings;
        if (includeAmenities)
        {
            query = query.Include(l => l.Amenities).ThenInclude(la => la.Amenity);
        }

        return query.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
    }

    public Task<Listing?> FindBySlugAsync(
        string slug,
        bool includeAmenities = false,
        CancellationToken cancellationToken = default)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        IQueryable<Listing> query = db.Listings;
        if (includeAmenities)
        {
            query = query.Include(l => l.Amenities).ThenInclude(la => la.Amenity);
        }

        return query.FirstOrDefaultAsync(l => l.Slug == normalized, cancellationToken);
    }

    public async Task<(IReadOnlyList<Listing> Items, int TotalCount)> GetByHostAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.Listings
            .AsNoTracking()
            .Include(l => l.Amenities)
            .Where(l => l.HostId == hostId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<Listing>> GetPublishedByHostAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        return await db.Listings
            .AsNoTracking()
            .Where(l => l.HostId == hostId && l.Status == ListingStatus.Published)
            .OrderByDescending(l => l.PublishedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Amenity>> GetAllAmenitiesAsync(CancellationToken cancellationToken = default)
    {
        return await db.Amenities
            .AsNoTracking()
            .OrderBy(a => a.Category)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<int>> GetExistingAmenityIdsAsync(
        IEnumerable<int> ids,
        CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return new HashSet<int>();
        }

        var found = await db.Amenities
            .AsNoTracking()
            .Where(a => idList.Contains(a.Id))
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        return found.ToHashSet();
    }

    public Task<WishlistItem?> FindWishlistItemAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken = default) =>
        db.WishlistItems.FirstOrDefaultAsync(w => w.UserId == userId && w.ListingId == listingId, cancellationToken);

    public Task<bool> IsWishlistedAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken = default) =>
        db.WishlistItems.AsNoTracking().AnyAsync(w => w.UserId == userId && w.ListingId == listingId, cancellationToken);

    public async Task<(IReadOnlyList<(WishlistItem Item, Listing? Listing)> Items, int TotalCount)> GetWishlistAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.WishlistItems
            .AsNoTracking()
            .Where(w => w.UserId == userId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(w => w.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var listingIds = items.Select(i => i.ListingId).Distinct().ToList();
        var listings = await db.Listings
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(l => listingIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, cancellationToken);

        var joined = items
            .Select(item => (item, listings.TryGetValue(item.ListingId, out var l) ? l : null))
            .ToList();

        return (joined, total);
    }

    public Task AddListingAsync(Listing listing, CancellationToken cancellationToken = default) =>
        db.Listings.AddAsync(listing, cancellationToken).AsTask();

    public Task AddWishlistItemAsync(WishlistItem item, CancellationToken cancellationToken = default) =>
        db.WishlistItems.AddAsync(item, cancellationToken).AsTask();

    public void RemoveWishlistItem(WishlistItem item) => db.WishlistItems.Remove(item);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);
}
