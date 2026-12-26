namespace StayFlow.SharedKernel.Listings;

public sealed record ListingPhotoItem(
    Guid Id,
    int SortOrder,
    bool IsCover,
    string? Caption,
    string ThumbnailUrl,
    string MediumUrl,
    string LargeUrl,
    string OriginalUrl);

public interface IListingPhotosProvider
{
    Task<int> GetPhotoCountAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ListingPhotoItem>> GetPhotosAsync(Guid listingId, CancellationToken cancellationToken = default);
}

public sealed record ListingHostSummary(
    Guid Id,
    string FirstName,
    string? AvatarUrl,
    DateTimeOffset JoinedAt,
    bool IsVerified,
    string? ResponseTimeHint,
    decimal? ResponseRate,
    bool HasPayoutMethod);

public interface IHostSummaryProvider
{
    Task<ListingHostSummary?> GetHostSummaryAsync(Guid hostId, CancellationToken cancellationToken = default);
}

public sealed record ListingBookingSettingsSnapshot(
    int MinNights,
    int MaxNights,
    int AdvanceNoticeDays,
    int BookingWindowDays,
    string CheckInTime,
    string CheckOutTime,
    bool InstantBook);

public sealed record ListingPricingSnapshot(
    long BasePrice,
    long? WeekendPrice,
    string Currency,
    long CleaningFee,
    int WeeklyDiscountPercent,
    int MonthlyDiscountPercent);

public interface IListingBookingInfoProvider
{
    Task<ListingPricingSnapshot?> GetPricingAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<ListingBookingSettingsSnapshot?> GetBookingSettingsAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<bool> HasFutureBookingsAsync(Guid listingId, CancellationToken cancellationToken = default);
}

public sealed record ListingLookupDto(
    Guid Id,
    Guid HostId,
    string Title,
    string Slug,
    string TimeZone,
    bool IsPublished,
    string CancellationPolicy,
    int MaxGuests);

public sealed record ListingAccessDetailsDto(
    Guid ListingId,
    string Title,
    string Line1,
    string City,
    string Region,
    string Country,
    string PostalCode,
    double Lat,
    double Lng,
    string QuietHours,
    bool SmokingAllowed,
    bool PetsAllowed,
    bool PartiesAllowed);

public interface IListingLookupProvider
{
    Task<ListingLookupDto?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<ListingLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);

    Task<ListingAccessDetailsDto?> GetAccessDetailsAsync(Guid listingId, CancellationToken cancellationToken = default);
}

public sealed record ListingRatingSummary(
    decimal AvgRating,
    int ReviewCount,
    decimal Cleanliness,
    decimal Accuracy,
    decimal Communication,
    decimal Location,
    decimal CheckIn,
    decimal Value);

public interface IListingRatingsProvider
{
    Task<ListingRatingSummary> GetRatingSummaryAsync(Guid listingId, CancellationToken cancellationToken = default);
}
