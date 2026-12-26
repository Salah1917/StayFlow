using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Search;

namespace StayFlow.Modules.Search.Services;

public sealed class NullListingSearchSource : IListingSearchSource
{
    public Task<PagedResult<ListingSearchDocument>> GetPublishedBatchAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PagedResult<ListingSearchDocument>([], page, pageSize, 0, 0));

    public Task<ListingSearchDocument?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingSearchDocument?>(null);
}

public sealed class NullBookingAvailabilitySeam : IBookingAvailabilitySeam
{
    public Task<IReadOnlySet<Guid>> GetUnavailableListingIdsAsync(
        IReadOnlyCollection<Guid> listingIds,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

    public Task<IReadOnlyDictionary<Guid, long>> CalculateTotalPricesAsync(
        IReadOnlyCollection<Guid> listingIds,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, long>>(new Dictionary<Guid, long>());
}

public sealed class NullListingRatingsProviderStub : IListingRatingsProvider
{
    public Task<ListingRatingSummary> GetRatingSummaryAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ListingRatingSummary(0m, 0, 0m, 0m, 0m, 0m, 0m, 0m));
}
