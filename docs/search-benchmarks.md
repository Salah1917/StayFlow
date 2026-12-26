# PostGIS Spatial Search & Benchmark Guide

This document describes the spatial indexing architecture behind `Search` (`search.listing_index`) and provides the reproducible workflow for running the **100,000-listing** PostGIS benchmark and verifying index usage with `EXPLAIN (ANALYZE, BUFFERS)`.

---

## 1. Index Architecture (`search.listing_index`)

`search.listing_index` is a denormalized, rebuildable PostgreSQL read model owned by the `Search` module:

```sql
-- Spatial GIST index on WGS-84 geography point (SRID 4326)
CREATE INDEX ix_listing_index_location_gist
    ON search.listing_index USING gist (location);

-- Inverted GIN index for all-required amenity containment queries (amenity_ids @> ARRAY[1,5,9])
CREATE INDEX ix_listing_index_amenities_gin
    ON search.listing_index USING gin (amenity_ids);

-- B-tree indexes for price-range filters and keyset sorting
CREATE INDEX ix_listing_index_base_price
    ON search.listing_index (base_price);

CREATE INDEX ix_listing_index_avg_rating
    ON search.listing_index (avg_rating);
```

### Query Patterns

1. **Radius Search (`GET /api/search/listings?lat=30.0444&lng=31.2357&radius_km=10`)**
   - Uses `ST_DWithin(location, ST_SetSRID(ST_MakePoint(:lng, :lat), 4326)::geography, :meters)` so PostgreSQL performs a **GIST index scan** over `ix_listing_index_location_gist` instead of a sequential scan.
   - Radius is capped at `200 km` (`422` otherwise).
2. **Map Viewport Search (`GET /api/search/listings?sw_lat=..&sw_lng=..&ne_lat=..&ne_lng=..`)**
   - Uses bounding-box envelope filtering (`ST_Intersects(location::geometry, ST_MakeEnvelope(...))` / `&&` bounding-box index scan) with viewport span capped at `10° × 10°`.
3. **Amenity Containment (`?amenities=1,5,9`)**
   - Translated to PostgreSQL array containment (`@>`) leveraging `ix_listing_index_amenities_gin`.
4. **Availability Exclusion & Page-Only Total Price**
   - Candidate IDs are filtered against `IBookingAvailabilitySeam` (`booking.calendar_entries` range overlap check `[check_in, check_out)`).
   - `PricingCalculator` computes exact `total_price` (with seasonal rules, discounts, cleaning, and guest fees) **only for the ≤ 50 rows on the returned page**.
5. **Keyset Cursor Pagination**
   - Deep pages use stable keyset tuples `(sort_column, listing_id)` encoded as Base64 cursors instead of `OFFSET`, avoiding linear scan degradation.

---

## 2. Seeding 100,000 Listings & 500,000 Calendar Entries

Run EF Core migrations first, then invoke `tools/StayFlow.Seeder` (which streams deterministic Bogus batches via PostgreSQL binary `COPY` and SQL Server `SqlBulkCopy`):

```bash
# Quick demo dataset (5 hosts, 20 listings, 100 calendar entries, 40 reviews)
dotnet run --project tools/StayFlow.Seeder -- --demo

# Full benchmark dataset (4,000 hosts, 100,000 listings across 16 cities, 500,000 non-overlapping calendar entries)
dotnet run --project tools/StayFlow.Seeder -- --listings 100000 --batch-size 5000
```

After bulk loading, refresh PostgreSQL planner statistics:

```sql
VACUUM ANALYZE search.listing_index;
VACUUM ANALYZE booking.calendar_entries;
```

---

## 3. Verifying GIST Index Usage (`EXPLAIN (ANALYZE, BUFFERS)`)

### With GIST Index (Expected Plan: `Bitmap Index Scan` / `Index Scan on ix_listing_index_location_gist`)

```sql
EXPLAIN (ANALYZE, BUFFERS)
SELECT listing_id, title, base_price, avg_rating,
       ST_Distance(location, ST_SetSRID(ST_MakePoint(31.2357, 30.0444), 4326)::geography) / 1000.0 AS distance_km
FROM search.listing_index
WHERE ST_DWithin(
    location,
    ST_SetSRID(ST_MakePoint(31.2357, 30.0444), 4326)::geography,
    10000.0
)
  AND max_guests >= 2
  AND amenity_ids @> ARRAY[1, 5, 9]
ORDER BY base_price ASC, listing_id ASC
LIMIT 21;
```

### Baseline Comparison (Without GIST Index)

To measure the before/after speedup in an isolated staging/local database:

```sql
BEGIN;
DROP INDEX search.ix_listing_index_location_gist;
-- Re-run the EXPLAIN (ANALYZE, BUFFERS) query above to observe Seq Scan + geodesic calculation on all 100k rows
ROLLBACK;
```

---

## 4. Target SLAs & Metrics

| Metric | Target | Instrumentation |
|---|---|---|
| Radius search p95 latency (100k rows) | **< 150 ms** | Prometheus histogram `search_query_duration_seconds` |
| Map pins cap | **≤ 500 pins** (or zoom-grid clusters) | `GET /api/search/map-pins` |
| Geocoding suggestions | **< 10 ms** (cached 24h) | `IGeocodingService` + `IMemoryCache` |
