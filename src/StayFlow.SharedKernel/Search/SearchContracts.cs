using StayFlow.SharedKernel.Common;

namespace StayFlow.SharedKernel.Search;

public sealed record ListingSearchDocument(
    Guid ListingId,
    string Title,
    string Slug,
    double Latitude,
    double Longitude,
    string PropertyType,
    string RoomType,
    int MaxGuests,
    int Bedrooms,
    long BasePrice,
    string Currency,
    decimal AvgRating,
    int RatingCount,
    int[] AmenityIds,
    string? CoverPhotoUrl,
    bool InstantBook,
    DateTimeOffset UpdatedAt);

public interface IListingSearchSource
{
    Task<PagedResult<ListingSearchDocument>> GetPublishedBatchAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<ListingSearchDocument?> GetByIdAsync(
        Guid listingId,
        CancellationToken cancellationToken = default);
}

public interface IBookingAvailabilitySeam
{
    Task<IReadOnlySet<Guid>> GetUnavailableListingIdsAsync(
        IReadOnlyCollection<Guid> listingIds,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, long>> CalculateTotalPricesAsync(
        IReadOnlyCollection<Guid> listingIds,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default);
}
