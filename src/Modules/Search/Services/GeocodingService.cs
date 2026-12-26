using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using StayFlow.Modules.Search.Contracts;
using StayFlow.Modules.Search.Data;

namespace StayFlow.Modules.Search.Services;

public interface IGeocodingService
{
    Task<IReadOnlyList<PlaceSuggestionResponse>> SuggestAsync(
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default);
}

public sealed class SeededPlacesGeocodingService(
    SearchDbContext db,
    IMemoryCache cache) : IGeocodingService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<PlaceSuggestionResponse>> SuggestAsync(
        string query,
        int maxResults = 5,
        CancellationToken cancellationToken = default)
    {
        var normalized = (query ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return [];
        }

        var limit = Math.Clamp(maxResults, 1, 10);
        var cacheKey = $"places:suggest:{normalized}:{limit}";
        if (cache.TryGetValue<IReadOnlyList<PlaceSuggestionResponse>>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        var places = await db.Places
            .AsNoTracking()
            .Where(p => p.Name.ToLower().Contains(normalized))
            .OrderByDescending(p => p.Name.ToLower().StartsWith(normalized))
            .ThenBy(p => p.Name)
            .Take(limit)
            .ToListAsync(cancellationToken);

        var result = places.Select(p => new PlaceSuggestionResponse(
            p.Name,
            p.CountryCode,
            p.Lat,
            p.Lng,
            [p.SwLng, p.SwLat, p.NeLng, p.NeLat])).ToArray();

        cache.Set(cacheKey, result, CacheTtl);
        return result;
    }
}
