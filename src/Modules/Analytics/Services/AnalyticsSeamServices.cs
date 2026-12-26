using Microsoft.Extensions.Caching.Memory;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Analytics.Services;

public interface IAnalyticsCache
{
    T? Get<T>(string key) where T : class;
    void Set<T>(string key, T value, TimeSpan ttl) where T : class;
    void Remove(string key);
}

public sealed class MemoryAnalyticsCache(IMemoryCache cache) : IAnalyticsCache
{
    public T? Get<T>(string key) where T : class => cache.Get<T>(key);

    public void Set<T>(string key, T value, TimeSpan ttl) where T : class => cache.Set(key, value, ttl);

    public void Remove(string key) => cache.Remove(key);
}

public sealed class NullHostResponseStatsForAnalytics : IHostResponseStatsProvider
{
    public Task<decimal?> GetResponseRateAsync(Guid hostId, CancellationToken cancellationToken = default) =>
        Task.FromResult<decimal?>(null);
}

public sealed class NullUpcomingCheckInsForAnalytics : IHostUpcomingCheckInsProvider
{
    public Task<IReadOnlyList<UpcomingCheckInSummary>> GetUpcomingCheckInsAsync(Guid hostId, int limit = 10, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UpcomingCheckInSummary>>([]);
}

public sealed class NullListingLookupForAnalytics : IListingLookupProvider
{
    public Task<ListingLookupDto?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingLookupDto?>(null);

    public Task<ListingLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingLookupDto?>(null);

    public Task<ListingAccessDetailsDto?> GetAccessDetailsAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingAccessDetailsDto?>(null);
}
