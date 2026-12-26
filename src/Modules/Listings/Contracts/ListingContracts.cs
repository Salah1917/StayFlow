using System.Text.Json.Serialization;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Listings.Contracts;

public sealed record ListingAddressDto(
    [property: JsonPropertyName("line1")] string Line1,
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("country")] string Country,
    [property: JsonPropertyName("postal_code")] string PostalCode);

public sealed record ListingLocationDto(
    [property: JsonPropertyName("lat")] double Lat,
    [property: JsonPropertyName("lng")] double Lng);

public sealed record HouseRulesDto(
    [property: JsonPropertyName("smoking")] bool Smoking,
    [property: JsonPropertyName("pets")] bool Pets,
    [property: JsonPropertyName("parties")] bool Parties,
    [property: JsonPropertyName("quiet_hours")] string? QuietHours);

public sealed record CreateOrUpdateListingRequest(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("property_type")] string PropertyType,
    [property: JsonPropertyName("room_type")] string RoomType,
    [property: JsonPropertyName("max_guests")] int MaxGuests,
    [property: JsonPropertyName("bedrooms")] int Bedrooms,
    [property: JsonPropertyName("beds")] int Beds,
    [property: JsonPropertyName("bathrooms")] decimal Bathrooms,
    [property: JsonPropertyName("address")] ListingAddressDto Address,
    [property: JsonPropertyName("location")] ListingLocationDto Location,
    [property: JsonPropertyName("time_zone")] string TimeZone,
    [property: JsonPropertyName("amenity_ids")] IReadOnlyList<int>? AmenityIds,
    [property: JsonPropertyName("house_rules")] HouseRulesDto HouseRules,
    [property: JsonPropertyName("cancellation_policy")] string CancellationPolicy);

public sealed record SetListingAmenitiesRequest(
    [property: JsonPropertyName("amenity_ids")] IReadOnlyList<int> AmenityIds);

public sealed record AdminUnpublishListingRequest(
    [property: JsonPropertyName("reason")] string Reason);

public sealed record AmenityDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("category")] string Category);

public sealed record AmenityGroupResponse(
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("amenities")] IReadOnlyList<AmenityDto> Amenities);

public sealed record HostListingResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("host_id")] Guid HostId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("property_type")] string PropertyType,
    [property: JsonPropertyName("room_type")] string RoomType,
    [property: JsonPropertyName("max_guests")] int MaxGuests,
    [property: JsonPropertyName("bedrooms")] int Bedrooms,
    [property: JsonPropertyName("beds")] int Beds,
    [property: JsonPropertyName("bathrooms")] decimal Bathrooms,
    [property: JsonPropertyName("address")] ListingAddressDto Address,
    [property: JsonPropertyName("location")] ListingLocationDto Location,
    [property: JsonPropertyName("time_zone")] string TimeZone,
    [property: JsonPropertyName("amenity_ids")] IReadOnlyList<int> AmenityIds,
    [property: JsonPropertyName("house_rules")] HouseRulesDto HouseRules,
    [property: JsonPropertyName("cancellation_policy")] string CancellationPolicy,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("unpublished_reason")] string? UnpublishedReason,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt);

public sealed record PublicListingDetailsResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("property_type")] string PropertyType,
    [property: JsonPropertyName("room_type")] string RoomType,
    [property: JsonPropertyName("max_guests")] int MaxGuests,
    [property: JsonPropertyName("bedrooms")] int Bedrooms,
    [property: JsonPropertyName("beds")] int Beds,
    [property: JsonPropertyName("bathrooms")] decimal Bathrooms,
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("country")] string Country,
    [property: JsonPropertyName("approximate_location")] ListingLocationDto ApproximateLocation,
    [property: JsonPropertyName("time_zone")] string TimeZone,
    [property: JsonPropertyName("photos")] IReadOnlyList<ListingPhotoItem> Photos,
    [property: JsonPropertyName("amenities")] IReadOnlyList<AmenityDto> Amenities,
    [property: JsonPropertyName("house_rules")] HouseRulesDto HouseRules,
    [property: JsonPropertyName("cancellation_policy")] string CancellationPolicy,
    [property: JsonPropertyName("cancellation_policy_text")] string CancellationPolicyText,
    [property: JsonPropertyName("host")] ListingHostSummary? Host,
    [property: JsonPropertyName("rating_summary")] ListingRatingSummary RatingSummary,
    [property: JsonPropertyName("pricing")] ListingPricingSnapshot? Pricing,
    [property: JsonPropertyName("booking_settings")] ListingBookingSettingsSnapshot? BookingSettings,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("is_wishlisted")] bool IsWishlisted);

public sealed record WishlistListingItemResponse(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("country")] string Country,
    [property: JsonPropertyName("cover_photo_url")] string? CoverPhotoUrl,
    [property: JsonPropertyName("base_price")] long? BasePrice,
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("unavailable")] bool Unavailable,
    [property: JsonPropertyName("availability_hint")] string AvailabilityHint,
    [property: JsonPropertyName("added_at")] DateTimeOffset AddedAt);
