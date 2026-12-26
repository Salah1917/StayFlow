using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Listings.Domain;

public sealed class Amenity : Entity<int>
{
    private Amenity()
    {
    }

    public Amenity(int id, string name, string slug, AmenityCategory category)
        : base(id)
    {
        Name = name;
        Slug = slug;
        Category = category;
    }

    public string Name { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public AmenityCategory Category { get; private set; }
}

public sealed class ListingAmenity
{
    private ListingAmenity()
    {
    }

    public ListingAmenity(Guid listingId, int amenityId)
    {
        ListingId = listingId;
        AmenityId = amenityId;
    }

    public Guid ListingId { get; private set; }

    public int AmenityId { get; private set; }

    public Amenity Amenity { get; private set; } = null!;
}

public sealed class WishlistItem : Entity<Guid>
{
    private WishlistItem()
    {
    }

    private WishlistItem(Guid id, Guid userId, Guid listingId, DateTimeOffset createdAt)
        : base(id)
    {
        UserId = userId;
        ListingId = listingId;
        CreatedAt = createdAt;
    }

    public Guid UserId { get; private set; }

    public Guid ListingId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static WishlistItem Create(Guid userId, Guid listingId, DateTimeOffset now) =>
        new(Guid.NewGuid(), userId, listingId, now);
}
