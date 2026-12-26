using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using StayFlow.Modules.Search.Contracts;
using StayFlow.Modules.Search.Data;
using StayFlow.Modules.Search.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Search;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Search.Services;

public sealed class SearchManager(
    SearchDbContext db,
    IListingSearchSource listingSource,
    IBookingAvailabilitySeam availabilitySeam,
    IGeocodingService geocodingService,
    ISearchMetrics metrics,
    IClock clock,
    ILogger<SearchManager> logger) : ISearchApi
{
    public const double MaxRadiusKm = 200.0;
    public const double MaxViewportDegrees = 10.0;
    public const int MaxLimit = 50;
    public const int MaxMapPins = 500;

    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), ListingIndexEntry.Srid);

    public async Task<Result<SearchListingsResponse>> SearchListingsAsync(
        SearchListingsQuery query,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var validation = ValidateAndParseQuery(query);
            if (!validation.IsSuccess)
            {
                return Fail<SearchListingsResponse>(validation.Error!);
            }

            var parsed = validation.Value;
            var candidates = await QuerySpatialAndAttributeCandidatesAsync(parsed, cancellationToken);

            // Exclude unavailable dates via Booking seam
            if (parsed.CheckIn.HasValue && parsed.CheckOut.HasValue && candidates.Count > 0)
            {
                var ids = candidates.Select(c => c.Entry.ListingId).ToArray();
                var unavailable = await availabilitySeam.GetUnavailableListingIdsAsync(
                    ids, parsed.CheckIn.Value, parsed.CheckOut.Value, cancellationToken);

                if (unavailable.Count > 0)
                {
                    candidates = candidates.Where(c => !unavailable.Contains(c.Entry.ListingId)).ToList();
                }
            }

            var sorted = SortCandidates(candidates, parsed.Sort);
            var totalEstimate = sorted.Count;

            // Keyset cursor filtering
            if (parsed.Cursor is not null)
            {
                sorted = ApplyKeysetCursor(sorted, parsed.Sort, parsed.Cursor).ToList();
            }

            var pagePlusOne = sorted.Take(parsed.Limit + 1).ToList();
            var hasMore = pagePlusOne.Count > parsed.Limit;
            var pageItems = hasMore ? pagePlusOne.Take(parsed.Limit).ToList() : pagePlusOne;

            // Compute total_price only for the returned page (<= 50 rows)
            IReadOnlyDictionary<Guid, long> totalPrices = new Dictionary<Guid, long>();
            if (parsed.CheckIn.HasValue && parsed.CheckOut.HasValue && pageItems.Count > 0)
            {
                totalPrices = await availabilitySeam.CalculateTotalPricesAsync(
                    pageItems.Select(p => p.Entry.ListingId).ToArray(),
                    parsed.CheckIn.Value,
                    parsed.CheckOut.Value,
                    cancellationToken);
            }

            var items = pageItems.Select(item =>
            {
                var (approxLat, approxLng) = ObscureCoordinates(item.Entry.ListingId, item.Entry.Latitude, item.Entry.Longitude);
                long? totalPrice = totalPrices.TryGetValue(item.Entry.ListingId, out var tp) ? tp : null;
                return new SearchListingItemResponse(
                    item.Entry.ListingId,
                    item.Entry.Slug,
                    item.Entry.Title,
                    item.Entry.CoverPhotoUrl,
                    approxLat,
                    approxLng,
                    item.Entry.BasePrice,
                    totalPrice,
                    item.Entry.Currency,
                    item.Entry.AvgRating,
                    item.Entry.RatingCount,
                    item.DistanceKm.HasValue ? Math.Round(item.DistanceKm.Value, 2) : null);
            }).ToArray();

            string? nextCursor = null;
            if (hasMore && pageItems.Count > 0)
            {
                nextCursor = EncodeCursor(parsed.Sort, pageItems[^1]);
            }

            sw.Stop();
            metrics.RecordSearchDuration(sw.Elapsed.TotalSeconds);
            logger.LogInformation(
                "Executed listing search (returned={ReturnedCount}, total_estimate={TotalEstimate}, sort={Sort}, has_dates={HasDates}, elapsed_ms={ElapsedMs})",
                items.Length,
                totalEstimate,
                parsed.Sort,
                parsed.CheckIn.HasValue && parsed.CheckOut.HasValue,
                sw.Elapsed.TotalMilliseconds);

            return Result<SearchListingsResponse>.Success(
                new SearchListingsResponse(items, new SearchMetaResponse(nextCursor, totalEstimate)));
        }
        finally
        {
            if (sw.IsRunning)
            {
                sw.Stop();
                metrics.RecordSearchDuration(sw.Elapsed.TotalSeconds);
            }
        }
    }

    public async Task<Result<IReadOnlyList<MapPinResponse>>> GetMapPinsAsync(
        SearchListingsQuery query,
        int? zoom = null,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateAndParseQuery(query);
        if (!validation.IsSuccess)
        {
            return Fail<IReadOnlyList<MapPinResponse>>(validation.Error!);
        }

        var parsed = validation.Value;
        var candidates = await QuerySpatialAndAttributeCandidatesAsync(parsed, cancellationToken);

        if (parsed.CheckIn.HasValue && parsed.CheckOut.HasValue && candidates.Count > 0)
        {
            var unavailable = await availabilitySeam.GetUnavailableListingIdsAsync(
                candidates.Select(c => c.Entry.ListingId).ToArray(),
                parsed.CheckIn.Value,
                parsed.CheckOut.Value,
                cancellationToken);
            if (unavailable.Count > 0)
            {
                candidates = candidates.Where(c => !unavailable.Contains(c.Entry.ListingId)).ToList();
            }
        }

        if (candidates.Count <= MaxMapPins && !zoom.HasValue)
        {
            var pins = candidates.Select(c =>
            {
                var (approxLat, approxLng) = ObscureCoordinates(c.Entry.ListingId, c.Entry.Latitude, c.Entry.Longitude);
                return new MapPinResponse(c.Entry.ListingId, approxLat, approxLng, c.Entry.BasePrice, null);
            }).ToArray();
            return Result<IReadOnlyList<MapPinResponse>>.Success(pins);
        }

        // Grid clustering sized by zoom (or default ~0.05 deg when exceeding 500)
        var effectiveZoom = zoom ?? 11;
        var gridSize = 360.0 / Math.Pow(2, Math.Clamp(effectiveZoom, 1, 18)) * 0.25;
        if (gridSize <= 0)
        {
            gridSize = 0.05;
        }

        var clusters = candidates
            .GroupBy(c => (
                LatCell: Math.Floor(c.Entry.Latitude / gridSize),
                LngCell: Math.Floor(c.Entry.Longitude / gridSize)))
            .Take(MaxMapPins)
            .Select(g =>
            {
                var list = g.ToList();
                if (list.Count == 1)
                {
                    var single = list[0].Entry;
                    var (approxLat, approxLng) = ObscureCoordinates(single.ListingId, single.Latitude, single.Longitude);
                    return new MapPinResponse(single.ListingId, approxLat, approxLng, single.BasePrice, null);
                }

                var avgLat = Math.Round(list.Average(x => x.Entry.Latitude), 4);
                var avgLng = Math.Round(list.Average(x => x.Entry.Longitude), 4);
                return new MapPinResponse(null, avgLat, avgLng, null, list.Count);
            })
            .ToArray();

        return Result<IReadOnlyList<MapPinResponse>>.Success(clusters);
    }

    public async Task<Result<IReadOnlyList<PlaceSuggestionResponse>>> SuggestPlacesAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        var results = await geocodingService.SuggestAsync(query, maxResults: 5, cancellationToken);
        return Result<IReadOnlyList<PlaceSuggestionResponse>>.Success(results);
    }

    public async Task<Result<ReindexResponse>> ReindexAllAsync(CancellationToken cancellationToken = default)
    {
        var page = 1;
        const int batchSize = 200;
        var totalIndexed = 0;

        var existingIds = await db.ListingIndex.Select(x => x.ListingId).ToListAsync(cancellationToken);
        var seenIds = new HashSet<Guid>();

        while (true)
        {
            var batch = await listingSource.GetPublishedBatchAsync(page, batchSize, cancellationToken);
            if (batch.Items.Count == 0)
            {
                break;
            }

            foreach (var doc in batch.Items)
            {
                seenIds.Add(doc.ListingId);
                await UpsertDocumentAsync(doc, cancellationToken);
                totalIndexed++;
            }

            await db.SaveChangesAsync(cancellationToken);

            if (page >= batch.TotalPages)
            {
                break;
            }
            page++;
        }

        // Remove stale entries no longer published
        var staleIds = existingIds.Where(id => !seenIds.Contains(id)).ToList();
        if (staleIds.Count > 0)
        {
            var staleRows = await db.ListingIndex.Where(x => staleIds.Contains(x.ListingId)).ToListAsync(cancellationToken);
            db.ListingIndex.RemoveRange(staleRows);
            await db.SaveChangesAsync(cancellationToken);
        }

        var now = clock.UtcNow;
        logger.LogInformation("Search index rebuild completed: {IndexedCount} listings indexed, {RemovedCount} stale removed",
            totalIndexed, staleIds.Count);

        return Result<ReindexResponse>.Success(new ReindexResponse(totalIndexed, now));
    }

    public async Task UpsertDocumentAsync(ListingSearchDocument doc, CancellationToken cancellationToken = default)
    {
        var existing = await db.ListingIndex.FirstOrDefaultAsync(x => x.ListingId == doc.ListingId, cancellationToken);
        if (existing is null)
        {
            var entry = ListingIndexEntry.Create(
                doc.ListingId,
                doc.Title,
                doc.Slug,
                doc.Latitude,
                doc.Longitude,
                doc.PropertyType,
                doc.RoomType,
                doc.MaxGuests,
                doc.Bedrooms,
                doc.BasePrice,
                doc.Currency,
                doc.AvgRating,
                doc.RatingCount,
                doc.AmenityIds,
                doc.CoverPhotoUrl,
                doc.InstantBook,
                doc.UpdatedAt);
            await db.ListingIndex.AddAsync(entry, cancellationToken);
        }
        else
        {
            existing.Title = doc.Title;
            existing.Slug = doc.Slug;
            existing.Location = ListingIndexEntry.CreatePoint(doc.Latitude, doc.Longitude);
            existing.PropertyType = doc.PropertyType;
            existing.RoomType = doc.RoomType;
            existing.MaxGuests = doc.MaxGuests;
            existing.Bedrooms = doc.Bedrooms;
            existing.BasePrice = doc.BasePrice;
            existing.Currency = doc.Currency;
            existing.AvgRating = doc.AvgRating;
            existing.RatingCount = doc.RatingCount;
            existing.AmenityIds = doc.AmenityIds;
            existing.CoverPhotoUrl = doc.CoverPhotoUrl;
            existing.InstantBook = doc.InstantBook;
            existing.UpdatedAt = doc.UpdatedAt;
        }
    }

    private async Task<List<(ListingIndexEntry Entry, double? DistanceKm)>> QuerySpatialAndAttributeCandidatesAsync(
        ParsedSearchQuery q,
        CancellationToken cancellationToken)
    {
        IQueryable<ListingIndexEntry> baseQuery = db.ListingIndex.AsNoTracking();

        if (q.Guests.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.MaxGuests >= q.Guests.Value);
        }
        if (q.MinPrice.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.BasePrice >= q.MinPrice.Value);
        }
        if (q.MaxPrice.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.BasePrice <= q.MaxPrice.Value);
        }
        if (!string.IsNullOrWhiteSpace(q.PropertyType))
        {
            baseQuery = baseQuery.Where(x => x.PropertyType == q.PropertyType);
        }
        if (!string.IsNullOrWhiteSpace(q.RoomType))
        {
            baseQuery = baseQuery.Where(x => x.RoomType == q.RoomType);
        }
        if (q.Bedrooms.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Bedrooms >= q.Bedrooms.Value);
        }
        if (q.InstantBook.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.InstantBook == q.InstantBook.Value);
        }
        if (q.MinRating.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.AvgRating >= q.MinRating.Value);
        }

        if (db.Database.IsNpgsql())
        {
            foreach (var reqId in q.RequiredAmenities)
            {
                var amenityId = reqId;
                baseQuery = baseQuery.Where(x => x.AmenityIds.Contains(amenityId));
            }

            if (q.Radius is { } r)
            {
                var center = ListingIndexEntry.CreatePoint(r.Lat, r.Lng);
                var radiusMeters = r.RadiusKm * 1000.0;

                var rows = await baseQuery
                    .Where(x => x.Location.IsWithinDistance(center, radiusMeters))
                    .Select(x => new { Entry = x, DistanceMeters = x.Location.Distance(center) })
                    .ToListAsync(cancellationToken);

                return rows.Select(row => (row.Entry, (double?)(row.DistanceMeters / 1000.0))).ToList();
            }

            if (q.Viewport is { } v)
            {
                var envelope = GeometryFactory.ToGeometry(new Envelope(v.SwLng, v.NeLng, v.SwLat, v.NeLat));
                var rows = await baseQuery
                    .Where(x => x.Location.Intersects(envelope))
                    .ToListAsync(cancellationToken);

                return rows.Select(x => (x, (double?)null)).ToList();
            }

            var allRows = await baseQuery.ToListAsync(cancellationToken);
            return allRows.Select(x => (x, (double?)null)).ToList();
        }

        // Non-Npgsql (InMemory unit tests) evaluation
        var materialized = await baseQuery.ToListAsync(cancellationToken);

        if (q.RequiredAmenities.Length > 0)
        {
            materialized = materialized
                .Where(x => q.RequiredAmenities.All(req => x.AmenityIds.Contains(req)))
                .ToList();
        }

        if (q.Radius is { } rad)
        {
            return materialized
                .Select(x => (Entry: x, Dist: HaversineKm(rad.Lat, rad.Lng, x.Latitude, x.Longitude)))
                .Where(x => x.Dist <= rad.RadiusKm)
                .Select(x => (x.Entry, (double?)x.Dist))
                .ToList();
        }

        if (q.Viewport is { } vp)
        {
            return materialized
                .Where(x => x.Latitude >= vp.SwLat && x.Latitude <= vp.NeLat
                    && x.Longitude >= vp.SwLng && x.Longitude <= vp.NeLng)
                .Select(x => (x, (double?)null))
                .ToList();
        }

        return materialized.Select(x => (x, (double?)null)).ToList();
    }

    private static List<(ListingIndexEntry Entry, double? DistanceKm)> SortCandidates(
        List<(ListingIndexEntry Entry, double? DistanceKm)> items,
        string sort) =>
        sort switch
        {
            "price_asc" => items.OrderBy(x => x.Entry.BasePrice).ThenBy(x => x.Entry.ListingId).ToList(),
            "price_desc" => items.OrderByDescending(x => x.Entry.BasePrice).ThenBy(x => x.Entry.ListingId).ToList(),
            "rating" => items.OrderByDescending(x => x.Entry.AvgRating).ThenBy(x => x.Entry.ListingId).ToList(),
            "distance" => items.OrderBy(x => x.DistanceKm ?? double.MaxValue).ThenBy(x => x.Entry.ListingId).ToList(),
            _ => items.OrderByDescending(x => x.Entry.AvgRating).ThenByDescending(x => x.Entry.RatingCount).ThenBy(x => x.Entry.ListingId).ToList()
        };

    private static IEnumerable<(ListingIndexEntry Entry, double? DistanceKm)> ApplyKeysetCursor(
        List<(ListingIndexEntry Entry, double? DistanceKm)> sorted,
        string sort,
        SearchCursor cursor)
    {
        return sort switch
        {
            "price_asc" => long.TryParse(cursor.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pAsc)
                ? sorted.Where(x => x.Entry.BasePrice > pAsc || (x.Entry.BasePrice == pAsc && x.Entry.ListingId.CompareTo(cursor.ListingId) > 0))
                : sorted,
            "price_desc" => long.TryParse(cursor.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pDesc)
                ? sorted.Where(x => x.Entry.BasePrice < pDesc || (x.Entry.BasePrice == pDesc && x.Entry.ListingId.CompareTo(cursor.ListingId) > 0))
                : sorted,
            "rating" => decimal.TryParse(cursor.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var rVal)
                ? sorted.Where(x => x.Entry.AvgRating < rVal || (x.Entry.AvgRating == rVal && x.Entry.ListingId.CompareTo(cursor.ListingId) > 0))
                : sorted,
            "distance" => double.TryParse(cursor.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var dVal)
                ? sorted.Where(x => (x.DistanceKm ?? double.MaxValue) > dVal
                    || (Math.Abs((x.DistanceKm ?? double.MaxValue) - dVal) < 1e-9 && x.Entry.ListingId.CompareTo(cursor.ListingId) > 0))
                : sorted,
            _ => sorted.SkipWhile(x => x.Entry.ListingId != cursor.ListingId).Skip(1)
        };
    }

    private static string EncodeCursor(string sort, (ListingIndexEntry Entry, double? DistanceKm) last)
    {
        var val = sort switch
        {
            "price_asc" or "price_desc" => last.Entry.BasePrice.ToString(CultureInfo.InvariantCulture),
            "rating" => last.Entry.AvgRating.ToString(CultureInfo.InvariantCulture),
            "distance" => (last.DistanceKm ?? double.MaxValue).ToString("R", CultureInfo.InvariantCulture),
            _ => last.Entry.ListingId.ToString("N")
        };

        var json = JsonSerializer.Serialize(new SearchCursor(sort, val, last.Entry.ListingId));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    private static SearchCursor? TryDecodeCursor(string? cursor, string expectedSort)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(cursor);
            var parsed = JsonSerializer.Deserialize<SearchCursor>(bytes);
            return parsed is not null && parsed.Sort == expectedSort ? parsed : null;
        }
        catch
        {
            return null;
        }
    }

    private static Result<ParsedSearchQuery> ValidateAndParseQuery(SearchListingsQuery q)
    {
        var hasAnyRadius = q.Lat.HasValue || q.Lng.HasValue || q.RadiusKm.HasValue;
        var hasFullRadius = q.Lat.HasValue && q.Lng.HasValue && q.RadiusKm.HasValue;
        var hasAnyViewport = q.SwLat.HasValue || q.SwLng.HasValue || q.NeLat.HasValue || q.NeLng.HasValue;
        var hasFullViewport = q.SwLat.HasValue && q.SwLng.HasValue && q.NeLat.HasValue && q.NeLng.HasValue;

        if (hasAnyRadius && hasAnyViewport)
        {
            return Fail<ParsedSearchQuery>("ambiguous_spatial_filter", "Supply either radius (lat/lng/radius_km) or map viewport (sw_lat/sw_lng/ne_lat/ne_lng), not both.", ErrorType.Validation);
        }

        if (hasAnyRadius && !hasFullRadius)
        {
            return Fail<ParsedSearchQuery>("incomplete_radius_filter", "lat, lng, and radius_km are all required for radius search.", ErrorType.Validation);
        }

        if (hasAnyViewport && !hasFullViewport)
        {
            return Fail<ParsedSearchQuery>("incomplete_viewport_filter", "sw_lat, sw_lng, ne_lat, and ne_lng are all required for viewport search.", ErrorType.Validation);
        }

        RadiusFilter? radius = null;
        if (hasFullRadius)
        {
            if (q.Lat!.Value is < -90 or > 90 || q.Lng!.Value is < -180 or > 180)
            {
                return Fail<ParsedSearchQuery>("invalid_coordinates", "lat must be -90..90 and lng must be -180..180.", ErrorType.Validation);
            }
            if (q.RadiusKm!.Value <= 0 || q.RadiusKm.Value > MaxRadiusKm)
            {
                return Fail<ParsedSearchQuery>("radius_out_of_bounds", $"radius_km must be between 0 and {MaxRadiusKm} km.", ErrorType.Validation);
            }
            radius = new RadiusFilter(q.Lat.Value, q.Lng.Value, q.RadiusKm.Value);
        }

        ViewportFilter? viewport = null;
        if (hasFullViewport)
        {
            if (q.SwLat!.Value >= q.NeLat!.Value || q.SwLng!.Value >= q.NeLng!.Value)
            {
                return Fail<ParsedSearchQuery>("invalid_viewport", "sw_lat must be < ne_lat and sw_lng must be < ne_lng.", ErrorType.Validation);
            }
            if (q.NeLat.Value - q.SwLat.Value > MaxViewportDegrees || q.NeLng.Value - q.SwLng.Value > MaxViewportDegrees)
            {
                return Fail<ParsedSearchQuery>("viewport_too_large", $"Map viewport span cannot exceed {MaxViewportDegrees} degrees.", ErrorType.Validation);
            }
            viewport = new ViewportFilter(q.SwLat.Value, q.SwLng.Value, q.NeLat.Value, q.NeLng.Value);
        }

        if (q.CheckIn.HasValue != q.CheckOut.HasValue)
        {
            return Fail<ParsedSearchQuery>("incomplete_dates", "Both check_in and check_out must be provided together.", ErrorType.Validation);
        }
        if (q.CheckIn.HasValue && q.CheckIn.Value >= q.CheckOut!.Value)
        {
            return Fail<ParsedSearchQuery>("invalid_dates", "check_in must be strictly before check_out.", ErrorType.Validation);
        }

        if (q.MinPrice.HasValue && q.MaxPrice.HasValue && q.MinPrice.Value > q.MaxPrice.Value)
        {
            return Fail<ParsedSearchQuery>("invalid_price_range", "min_price cannot exceed max_price.", ErrorType.Validation);
        }

        var amenityIds = new List<int>();
        if (!string.IsNullOrWhiteSpace(q.Amenities))
        {
            foreach (var token in q.Amenities.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(token, out var id))
                {
                    return Fail<ParsedSearchQuery>("invalid_amenities", "amenities must be comma-separated integers.", ErrorType.Validation);
                }
                amenityIds.Add(id);
            }
        }

        var sort = string.IsNullOrWhiteSpace(q.Sort) ? "relevance" : q.Sort.Trim().ToLowerInvariant();
        if (sort is not ("price_asc" or "price_desc" or "rating" or "distance" or "relevance"))
        {
            return Fail<ParsedSearchQuery>("invalid_sort", "Unsupported sort option.", ErrorType.Validation);
        }

        var limit = q.Limit <= 0 ? 20 : Math.Min(q.Limit, MaxLimit);
        var decodedCursor = TryDecodeCursor(q.Cursor, sort);

        return Result<ParsedSearchQuery>.Success(new ParsedSearchQuery(
            radius,
            viewport,
            q.CheckIn,
            q.CheckOut,
            q.Guests,
            q.MinPrice,
            q.MaxPrice,
            q.PropertyType?.Trim().ToLowerInvariant(),
            q.RoomType?.Trim().ToLowerInvariant(),
            amenityIds.Distinct().ToArray(),
            q.Bedrooms,
            q.InstantBook,
            q.MinRating,
            sort,
            decodedCursor,
            limit));
    }

    private static (double Lat, double Lng) ObscureCoordinates(Guid listingId, double exactLat, double exactLng)
    {
        var bytes = listingId.ToByteArray();
        var angleRadians = (BitConverter.ToUInt32(bytes, 0) % 360) * Math.PI / 180.0;
        var distanceMeters = 140.0 + (BitConverter.ToUInt32(bytes, 4) % 120);

        const double earthRadiusMeters = 6_371_000.0;
        var latOffsetDeg = (distanceMeters * Math.Cos(angleRadians) / earthRadiusMeters) * (180.0 / Math.PI);
        var cosLat = Math.Max(0.01, Math.Cos(exactLat * Math.PI / 180.0));
        var lngOffsetDeg = (distanceMeters * Math.Sin(angleRadians) / (earthRadiusMeters * cosLat)) * (180.0 / Math.PI);

        return (
            Math.Clamp(Math.Round(exactLat + latOffsetDeg, 4), -90.0, 90.0),
            Math.Clamp(Math.Round(exactLng + lngOffsetDeg, 4), -180.0, 180.0));
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));

    private sealed record RadiusFilter(double Lat, double Lng, double RadiusKm);
    private sealed record ViewportFilter(double SwLat, double SwLng, double NeLat, double NeLng);
    private sealed record SearchCursor(string Sort, string Value, Guid ListingId);
    private sealed record ParsedSearchQuery(
        RadiusFilter? Radius,
        ViewportFilter? Viewport,
        DateOnly? CheckIn,
        DateOnly? CheckOut,
        int? Guests,
        long? MinPrice,
        long? MaxPrice,
        string? PropertyType,
        string? RoomType,
        int[] RequiredAmenities,
        int? Bedrooms,
        bool? InstantBook,
        decimal? MinRating,
        string Sort,
        SearchCursor? Cursor,
        int Limit);
}
