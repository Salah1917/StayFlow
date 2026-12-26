using System.Text.Json.Serialization;

namespace StayFlow.Modules.Media.Contracts;

public sealed record CreateImageRequest(
    [property: JsonPropertyName("kind")] string? Kind);

public sealed record ImageVariantResponse(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height);

public sealed record ImageResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("original_url")] string OriginalUrl,
    [property: JsonPropertyName("variants")] IReadOnlyList<ImageVariantResponse> Variants,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record ListingPhotoResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("sort_order")] int SortOrder,
    [property: JsonPropertyName("is_cover")] bool IsCover,
    [property: JsonPropertyName("caption")] string? Caption,
    [property: JsonPropertyName("original_url")] string OriginalUrl,
    [property: JsonPropertyName("variants")] IReadOnlyList<ImageVariantResponse> Variants,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record ReorderListingPhotosRequest(
    [property: JsonPropertyName("photo_ids")] IReadOnlyList<Guid> PhotoIds);

public sealed record UpdateListingPhotoRequest(
    [property: JsonPropertyName("caption")] string? Caption,
    [property: JsonPropertyName("is_cover")] bool? IsCover);
