using Microsoft.Extensions.Caching.Memory;
using StayFlow.Modules.Listings.Contracts;

namespace StayFlow.Modules.Listings.Services;

public sealed class AmenitiesCache(IMemoryCache cache)
{
    private const string CacheKey = "listings:amenities:grouped";
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(1);

    public bool TryGet(out IReadOnlyList<AmenityGroupResponse> groups)
    {
        var cached = cache.Get<IReadOnlyList<AmenityGroupResponse>>(CacheKey);
        groups = cached!;
        return cached is not null;
    }

    public void Set(IReadOnlyList<AmenityGroupResponse> groups) => cache.Set(CacheKey, groups, Ttl);
}

public sealed class PublicListingCache(IMemoryCache cache)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private static string SlugKey(string slug) => $"listings:public:{slug.Trim().ToLowerInvariant()}";
    private static string IdToSlugKey(Guid id) => $"listings:id-slug:{id}";

    public bool TryGet(string slug, out PublicListingDetailsResponse payload)
    {
        var cached = cache.Get<PublicListingDetailsResponse>(SlugKey(slug));
        payload = cached!;
        return cached is not null;
    }

    public void Set(Guid listingId, string slug, PublicListingDetailsResponse payload)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        cache.Set(SlugKey(normalized), payload, Ttl);
        cache.Set(IdToSlugKey(listingId), normalized, Ttl);
    }

    public void InvalidateBySlug(string slug) => cache.Remove(SlugKey(slug));

    public void InvalidateById(Guid listingId)
    {
        if (cache.TryGetValue<string>(IdToSlugKey(listingId), out var slug) && !string.IsNullOrWhiteSpace(slug))
        {
            cache.Remove(SlugKey(slug));
            cache.Remove(IdToSlugKey(listingId));
        }
    }
}
