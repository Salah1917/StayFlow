using System.Text.RegularExpressions;
using NetTopologySuite.Geometries;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Listings.Domain;

public sealed record PublishRuleFailure(string Code, string Message);

public sealed partial class Listing : AggregateRoot<Guid>
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 5000;
    public const int Srid = 4326;

    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), Srid);
    private readonly List<ListingAmenity> _amenities = [];

    private Listing()
    {
    }

    private Listing(
        Guid id,
        Guid hostId,
        string title,
        string slug,
        string description,
        string propertyType,
        string roomType,
        int maxGuests,
        int bedrooms,
        int beds,
        decimal bathrooms,
        ListingAddress address,
        Point location,
        string timeZone,
        HouseRules houseRules,
        string cancellationPolicy,
        DateTimeOffset now)
        : base(id)
    {
        HostId = hostId;
        Title = title;
        Slug = slug;
        Description = description;
        PropertyType = propertyType;
        RoomType = roomType;
        MaxGuests = maxGuests;
        Bedrooms = bedrooms;
        Beds = beds;
        Bathrooms = bathrooms;
        Address = address;
        Location = location;
        TimeZone = timeZone;
        HouseRules = houseRules;
        CancellationPolicy = cancellationPolicy;
        Status = ListingStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid HostId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string PropertyType { get; private set; } = string.Empty;
    public string RoomType { get; private set; } = string.Empty;
    public int MaxGuests { get; private set; }
    public int Bedrooms { get; private set; }
    public int Beds { get; private set; }
    public decimal Bathrooms { get; private set; }
    public ListingAddress Address { get; private set; } = null!;
    public Point Location { get; private set; } = null!;
    public string TimeZone { get; private set; } = string.Empty;
    public HouseRules HouseRules { get; private set; } = null!;
    public string CancellationPolicy { get; private set; } = string.Empty;
    public ListingStatus Status { get; private set; }
    public string? UnpublishedReason { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }

    public IReadOnlyList<ListingAmenity> Amenities => _amenities.AsReadOnly();

    public double Latitude => Location.Y;
    public double Longitude => Location.X;

    public static Listing Create(
        Guid hostId,
        string title,
        string description,
        string propertyType,
        string roomType,
        int maxGuests,
        int bedrooms,
        int beds,
        decimal bathrooms,
        ListingAddress address,
        double latitude,
        double longitude,
        string timeZone,
        HouseRules houseRules,
        string cancellationPolicy,
        DateTimeOffset now)
    {
        if (hostId == Guid.Empty)
        {
            throw new DomainException("Host ID is required.");
        }

        var validated = ValidateFields(
            title, description, propertyType, roomType,
            maxGuests, bedrooms, beds, bathrooms,
            latitude, longitude, timeZone, cancellationPolicy);

        var id = Guid.NewGuid();
        var slug = GenerateSlug(validated.Title, id);
        var point = CreatePoint(latitude, longitude);

        return new Listing(
            id,
            hostId,
            validated.Title,
            slug,
            validated.Description,
            validated.PropertyType,
            validated.RoomType,
            maxGuests,
            bedrooms,
            beds,
            bathrooms,
            address,
            point,
            validated.TimeZone,
            houseRules,
            validated.CancellationPolicy,
            now);
    }

    public void Update(
        string title,
        string description,
        string propertyType,
        string roomType,
        int maxGuests,
        int bedrooms,
        int beds,
        decimal bathrooms,
        ListingAddress address,
        double latitude,
        double longitude,
        string timeZone,
        HouseRules houseRules,
        string cancellationPolicy,
        DateTimeOffset now)
    {
        var validated = ValidateFields(
            title, description, propertyType, roomType,
            maxGuests, bedrooms, beds, bathrooms,
            latitude, longitude, timeZone, cancellationPolicy);

        Title = validated.Title;
        Description = validated.Description;
        PropertyType = validated.PropertyType;
        RoomType = validated.RoomType;
        MaxGuests = maxGuests;
        Bedrooms = bedrooms;
        Beds = beds;
        Bathrooms = bathrooms;
        Address = address;
        Location = CreatePoint(latitude, longitude);
        TimeZone = validated.TimeZone;
        HouseRules = houseRules;
        CancellationPolicy = validated.CancellationPolicy;
        UpdatedAt = now;
    }

    public void SetAmenities(IEnumerable<int> amenityIds)
    {
        _amenities.Clear();
        foreach (var id in amenityIds.Distinct())
        {
            _amenities.Add(new ListingAmenity(Id, id));
        }
    }

    public IReadOnlyList<PublishRuleFailure> ValidatePublishChecklist(
        int photoCount,
        long? basePriceMinorUnits,
        bool hostHasPayoutMethod)
    {
        var failures = new List<PublishRuleFailure>();

        if (string.IsNullOrWhiteSpace(Title))
        {
            failures.Add(new PublishRuleFailure("title_missing", "Listing title is required."));
        }

        if (string.IsNullOrWhiteSpace(Description) || Description.Trim().Length < ListingConstants.MinDescriptionLength)
        {
            failures.Add(new PublishRuleFailure(
                "description_too_short",
                $"Description must be at least {ListingConstants.MinDescriptionLength} characters."));
        }

        if (photoCount < ListingConstants.MinPhotosToPublish)
        {
            failures.Add(new PublishRuleFailure(
                "insufficient_photos",
                $"At least {ListingConstants.MinPhotosToPublish} photos are required to publish (currently {photoCount})."));
        }

        if (Location is null || double.IsNaN(Location.X) || double.IsNaN(Location.Y))
        {
            failures.Add(new PublishRuleFailure("location_missing", "Valid listing location coordinates are required."));
        }

        if (!basePriceMinorUnits.HasValue || basePriceMinorUnits.Value <= 0)
        {
            failures.Add(new PublishRuleFailure("base_price_missing", "Base nightly price must be configured before publishing."));
        }

        if (string.IsNullOrWhiteSpace(CancellationPolicy) ||
            !ListingConstants.CancellationPolicies.Contains(CancellationPolicy, StringComparer.OrdinalIgnoreCase))
        {
            failures.Add(new PublishRuleFailure("cancellation_policy_missing", "A valid cancellation policy is required."));
        }

        if (!hostHasPayoutMethod)
        {
            failures.Add(new PublishRuleFailure("payout_method_missing", "Host must configure a payout method before publishing."));
        }

        return failures;
    }

    public void Publish(DateTimeOffset now)
    {
        Status = ListingStatus.Published;
        PublishedAt ??= now;
        UnpublishedReason = null;
        UpdatedAt = now;
    }

    public void Unpublish(string? reason, DateTimeOffset now)
    {
        Status = ListingStatus.Unpublished;
        UnpublishedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedAt = now;
    }

    public void SoftDelete(DateTimeOffset now)
    {
        DeletedAt = now;
        Status = ListingStatus.Unpublished;
        UpdatedAt = now;
    }

    public static bool IsValidTimeZone(string? timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone))
        {
            return false;
        }

        var trimmed = timeZone.Trim();
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out _))
        {
            return false;
        }

        // Prefer IANA IDs (contain '/' or 'UTC' / 'Etc/') rather than legacy Windows names like "Egypt Standard Time".
        return trimmed.Equals("UTC", StringComparison.OrdinalIgnoreCase) || trimmed.Contains('/');
    }

    public static Point CreatePoint(double latitude, double longitude) =>
        GeometryFactory.CreatePoint(new Coordinate(longitude, latitude));

    private static (string Title, string Description, string PropertyType, string RoomType, string TimeZone, string CancellationPolicy)
        ValidateFields(
            string title,
            string description,
            string propertyType,
            string roomType,
            int maxGuests,
            int bedrooms,
            int beds,
            decimal bathrooms,
            double latitude,
            double longitude,
            string timeZone,
            string cancellationPolicy)
    {
        var trimmedTitle = (title ?? string.Empty).Trim();
        if (trimmedTitle.Length == 0 || trimmedTitle.Length > MaxTitleLength)
        {
            throw new DomainException($"Title must be between 1 and {MaxTitleLength} characters.");
        }

        var trimmedDesc = (description ?? string.Empty).Trim();
        if (trimmedDesc.Length > MaxDescriptionLength)
        {
            throw new DomainException($"Description cannot exceed {MaxDescriptionLength} characters.");
        }

        var normalizedProperty = (propertyType ?? string.Empty).Trim().ToLowerInvariant();
        if (!ListingConstants.PropertyTypes.Contains(normalizedProperty, StringComparer.Ordinal))
        {
            throw new DomainException($"Unknown property_type '{propertyType}'.");
        }

        var normalizedRoom = (roomType ?? string.Empty).Trim().ToLowerInvariant();
        if (!ListingConstants.RoomTypes.Contains(normalizedRoom, StringComparer.Ordinal))
        {
            throw new DomainException($"Unknown room_type '{roomType}'.");
        }

        if (maxGuests < 1 || maxGuests > 50)
        {
            throw new DomainException("max_guests must be between 1 and 50.");
        }

        if (bedrooms < 0 || beds < 0 || bathrooms < 0)
        {
            throw new DomainException("bedrooms, beds, and bathrooms cannot be negative.");
        }

        if (latitude is < -90.0 or > 90.0 || double.IsNaN(latitude))
        {
            throw new DomainException("Latitude must be between -90 and 90.");
        }

        if (longitude is < -180.0 or > 180.0 || double.IsNaN(longitude))
        {
            throw new DomainException("Longitude must be between -180 and 180.");
        }

        if (!IsValidTimeZone(timeZone))
        {
            throw new DomainException($"Unknown IANA time_zone '{timeZone}'.");
        }

        var normalizedPolicy = (cancellationPolicy ?? string.Empty).Trim().ToLowerInvariant();
        if (!ListingConstants.CancellationPolicies.Contains(normalizedPolicy, StringComparer.Ordinal))
        {
            throw new DomainException($"Unknown cancellation_policy '{cancellationPolicy}'.");
        }

        return (trimmedTitle, trimmedDesc, normalizedProperty, normalizedRoom, timeZone.Trim(), normalizedPolicy);
    }

    private static string GenerateSlug(string title, Guid id)
    {
        var baseSlug = NonSlugRegex().Replace(title.ToLowerInvariant(), "-").Trim('-');
        if (baseSlug.Length > 60)
        {
            baseSlug = baseSlug[..60].Trim('-');
        }
        if (string.IsNullOrWhiteSpace(baseSlug))
        {
            baseSlug = "stay";
        }

        return $"{baseSlug}-{id.ToString("N")[..8]}";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugRegex();
}
