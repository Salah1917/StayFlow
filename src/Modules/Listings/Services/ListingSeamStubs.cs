using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Listings.Services;

public sealed class NullListingPhotosProvider : IListingPhotosProvider
{
    public Task<int> GetPhotoCountAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task<IReadOnlyList<ListingPhotoItem>> GetPhotosAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ListingPhotoItem>>([]);
}

public sealed class NullHostSummaryProvider : IHostSummaryProvider
{
    public Task<ListingHostSummary?> GetHostSummaryAsync(Guid hostId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingHostSummary?>(null);
}

public sealed class NullListingBookingInfoProvider : IListingBookingInfoProvider
{
    public Task<ListingPricingSnapshot?> GetPricingAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingPricingSnapshot?>(null);

    public Task<ListingBookingSettingsSnapshot?> GetBookingSettingsAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingBookingSettingsSnapshot?>(null);

    public Task<bool> HasFutureBookingsAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}

public sealed class NullListingRatingsProvider : IListingRatingsProvider
{
    public Task<ListingRatingSummary> GetRatingSummaryAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ListingRatingSummary(0m, 0, 0m, 0m, 0m, 0m, 0m, 0m));
}
