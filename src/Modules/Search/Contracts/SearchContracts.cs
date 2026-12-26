using System.Text.Json.Serialization;

namespace StayFlow.Modules.Search.Contracts;

public sealed record SearchListingsQuery(
    double? Lat,
    double? Lng,
    double? RadiusKm,
    double? SwLat,
    double? SwLng,
    double? NeLat,
    double? NeLng,
    DateOnly? CheckIn,
    DateOnly? CheckOut,
    int? Guests,
    long? MinPrice,
    long? MaxPrice,
    string? PropertyType,
    string? RoomType,
    string? Amenities,
    int? Bedrooms,
    bool? InstantBook,
    decimal? MinRating,
    string? Sort,
    string? Cursor,
    int Limit = 20);

public sealed record SearchListingItemResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("cover_photo_url")] string? CoverPhotoUrl,
    [property: JsonPropertyName("lat")] double Lat,
    [property: JsonPropertyName("lng")] double Lng,
    [property: JsonPropertyName("price_per_night")] long PricePerNight,
    [property: JsonPropertyName("total_price")] long? TotalPrice,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("avg_rating")] decimal AvgRating,
    [property: JsonPropertyName("rating_count")] int RatingCount,
    [property: JsonPropertyName("distance_km")] double? DistanceKm);

public sealed record SearchMetaResponse(
    [property: JsonPropertyName("next_cursor")] string? NextCursor,
    [property: JsonPropertyName("total_estimate")] int TotalEstimate);

public sealed record SearchListingsResponse(
    [property: JsonPropertyName("data")] IReadOnlyList<SearchListingItemResponse> Data,
    [property: JsonPropertyName("meta")] SearchMetaResponse Meta);

public sealed record MapPinResponse(
    [property: JsonPropertyName("id")] Guid? Id,
    [property: JsonPropertyName("lat")] double Lat,
    [property: JsonPropertyName("lng")] double Lng,
    [property: JsonPropertyName("price")] long? Price,
    [property: JsonPropertyName("count")] int? Count);

public sealed record PlaceSuggestionResponse(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("country_code")] string CountryCode,
    [property: JsonPropertyName("lat")] double Lat,
    [property: JsonPropertyName("lng")] double Lng,
    [property: JsonPropertyName("bbox")] double[] Bbox);

public sealed record ReindexResponse(
    [property: JsonPropertyName("indexed_count")] int IndexedCount,
    [property: JsonPropertyName("completed_at")] DateTimeOffset CompletedAt);
