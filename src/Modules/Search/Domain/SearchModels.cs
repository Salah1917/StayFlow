using NetTopologySuite.Geometries;

namespace StayFlow.Modules.Search.Domain;

public sealed class ListingIndexEntry
{
    public const int Srid = 4326;
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), Srid);

    private ListingIndexEntry()
    {
        Title = string.Empty;
        Slug = string.Empty;
        PropertyType = string.Empty;
        RoomType = string.Empty;
        Currency = "USD";
        AmenityIds = [];
        Location = CreatePoint(0, 0);
    }

    public Guid ListingId { get; set; }
    public string Title { get; set; }
    public string Slug { get; set; }
    public Point Location { get; set; }
    public string PropertyType { get; set; }
    public string RoomType { get; set; }
    public int MaxGuests { get; set; }
    public int Bedrooms { get; set; }
    public long BasePrice { get; set; }
    public string Currency { get; set; }
    public decimal AvgRating { get; set; }
    public int RatingCount { get; set; }
    public int[] AmenityIds { get; set; }
    public string? CoverPhotoUrl { get; set; }
    public bool InstantBook { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public double Latitude => Location.Y;
    public double Longitude => Location.X;

    public static Point CreatePoint(double lat, double lng) =>
        GeometryFactory.CreatePoint(new Coordinate(lng, lat));

    public static ListingIndexEntry Create(
        Guid listingId,
        string title,
        string slug,
        double lat,
        double lng,
        string propertyType,
        string roomType,
        int maxGuests,
        int bedrooms,
        long basePrice,
        string currency,
        decimal avgRating,
        int ratingCount,
        int[] amenityIds,
        string? coverPhotoUrl,
        bool instantBook,
        DateTimeOffset updatedAt) =>
        new()
        {
            ListingId = listingId,
            Title = title,
            Slug = slug,
            Location = CreatePoint(lat, lng),
            PropertyType = propertyType,
            RoomType = roomType,
            MaxGuests = maxGuests,
            Bedrooms = bedrooms,
            BasePrice = basePrice,
            Currency = currency,
            AvgRating = avgRating,
            RatingCount = ratingCount,
            AmenityIds = amenityIds,
            CoverPhotoUrl = coverPhotoUrl,
            InstantBook = instantBook,
            UpdatedAt = updatedAt
        };
}

public sealed class SeededPlace
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double SwLat { get; set; }
    public double SwLng { get; set; }
    public double NeLat { get; set; }
    public double NeLng { get; set; }
}
