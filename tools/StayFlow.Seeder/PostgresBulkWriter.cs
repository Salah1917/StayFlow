using NetTopologySuite.Geometries;
using Npgsql;
using NpgsqlTypes;
using Serilog;

namespace StayFlow.Seeder;

public sealed class PostgresBulkWriter : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger _logger;

    public PostgresBulkWriter(string connectionString, ILogger logger)
    {
        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseNetTopologySuite();
        _dataSource = builder.Build();
        _logger = logger;
    }

    public async Task WriteBatchAsync(SeedBatch batch, CancellationToken cancellationToken)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await CopyListingsAsync(conn, batch.Listings, cancellationToken);
        await CopyListingAmenitiesAsync(conn, batch.Listings, cancellationToken);
        await CopyListingPricingsAsync(conn, batch.Listings, cancellationToken);
        await CopyListingBookingSettingsAsync(conn, batch.Listings, cancellationToken);
        await CopyBookingsAsync(conn, batch.Bookings, cancellationToken);
        await CopyCalendarEntriesAsync(conn, batch.CalendarEntries, cancellationToken);
        await CopySearchIndexAsync(conn, batch.Listings, cancellationToken);
    }

    private static async Task CopyListingsAsync(NpgsqlConnection conn, IReadOnlyList<SeedListingRow> rows, CancellationToken ct)
    {
        await using var writer = await conn.BeginBinaryImportAsync(
            """
            COPY listings.listings (
                id, host_id, title, slug, description, property_type, room_type,
                max_guests, bedrooms, beds, bathrooms,
                address_line1, address_city, address_region, address_country, address_postal_code,
                location, time_zone,
                rule_smoking, rule_pets, rule_parties, rule_quiet_hours,
                cancellation_policy, status, unpublished_reason, deleted_at,
                created_at, updated_at, published_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            ct);

        foreach (var r in rows)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(r.HostId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(r.Title, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.Slug, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.Description, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.PropertyType, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.RoomType, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.MaxGuests, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.Bedrooms, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.Beds, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.Bathrooms, NpgsqlDbType.Numeric, ct);
            await writer.WriteAsync(r.AddressLine1, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.City, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.Region, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.CountryCode, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.PostalCode, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(new Point(r.Longitude, r.Latitude) { SRID = 4326 }, NpgsqlDbType.Geography, ct);
            await writer.WriteAsync(r.TimeZone, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.RuleSmoking, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(r.RulePets, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(r.RuleParties, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(r.QuietHours, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.CancellationPolicy, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync("Published", NpgsqlDbType.Varchar, ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }

    private static async Task CopyListingAmenitiesAsync(NpgsqlConnection conn, IReadOnlyList<SeedListingRow> rows, CancellationToken ct)
    {
        await using var writer = await conn.BeginBinaryImportAsync(
            "COPY listings.listing_amenities (listing_id, amenity_id) FROM STDIN (FORMAT BINARY)",
            ct);

        foreach (var r in rows)
        {
            foreach (var amenityId in r.AmenityIds)
            {
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid, ct);
                await writer.WriteAsync(amenityId, NpgsqlDbType.Integer, ct);
            }
        }

        await writer.CompleteAsync(ct);
    }

    private static async Task CopyListingPricingsAsync(NpgsqlConnection conn, IReadOnlyList<SeedListingRow> rows, CancellationToken ct)
    {
        await using var writer = await conn.BeginBinaryImportAsync(
            """
            COPY booking.listing_pricings (
                listing_id, base_price, weekend_price, currency, cleaning_fee,
                weekly_discount_percent, monthly_discount_percent,
                seasonal_rules, date_overrides,
                early_bird_min_days, early_bird_discount_percent,
                last_minute_max_days, last_minute_discount_percent,
                occupancy_threshold_percent, occupancy_surge_percent,
                created_at, updated_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            ct);

        foreach (var r in rows)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(r.BasePrice, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(r.WeekendPrice, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync("USD", NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.CleaningFee, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(r.WeeklyDiscountPercent, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.MonthlyDiscountPercent, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync("[]", NpgsqlDbType.Jsonb, ct);
            await writer.WriteAsync("[]", NpgsqlDbType.Jsonb, ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(0, NpgsqlDbType.Integer, ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(0, NpgsqlDbType.Integer, ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(0, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }

    private static async Task CopyListingBookingSettingsAsync(NpgsqlConnection conn, IReadOnlyList<SeedListingRow> rows, CancellationToken ct)
    {
        await using var writer = await conn.BeginBinaryImportAsync(
            """
            COPY booking.listing_booking_settings (
                listing_id, min_nights, max_nights, advance_notice_days, booking_window_days,
                check_in_time, check_out_time, instant_book, created_at, updated_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            ct);

        var checkIn = new TimeOnly(15, 0);
        var checkOut = new TimeOnly(11, 0);

        foreach (var r in rows)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(1, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(30, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(1, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(365, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(checkIn, NpgsqlDbType.Time, ct);
            await writer.WriteAsync(checkOut, NpgsqlDbType.Time, ct);
            await writer.WriteAsync(r.InstantBook, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }

    private static async Task CopyBookingsAsync(NpgsqlConnection conn, IReadOnlyList<SeedBookingRow> rows, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return;
        }

        await using var writer = await conn.BeginBinaryImportAsync(
            """
            COPY booking.bookings (
                id, listing_id, guest_id, host_id, check_in, check_out,
                adults, children, infants, message_to_host, status, confirmation_code,
                currency, accommodation_subtotal, net_accommodation, first_night_price,
                cleaning_fee, guest_service_fee, host_service_fee, total_amount,
                nightly_breakdown_json, cancellation_policy, cancellation_policy_version,
                cancellation_policy_text, listing_time_zone, check_in_time, check_out_time,
                hold_expires_at, confirmed_at, checked_in_at, completed_at,
                cancelled_at, cancelled_by, cancellation_reason, refund_amount,
                host_penalty_recorded, created_at, updated_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            ct);

        foreach (var b in rows)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(b.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(b.ListingId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(b.GuestId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(b.HostId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(b.CheckIn, NpgsqlDbType.Date, ct);
            await writer.WriteAsync(b.CheckOut, NpgsqlDbType.Date, ct);
            await writer.WriteAsync(b.Adults, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(b.Children, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(b.Infants, NpgsqlDbType.Integer, ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(b.Status, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(b.ConfirmationCode, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync("USD", NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(b.AccommodationSubtotal, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.NetAccommodation, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.FirstNightPrice, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.CleaningFee, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.GuestServiceFee, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.HostServiceFee, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.TotalAmount, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(b.NightlyBreakdownJson, NpgsqlDbType.Jsonb, ct);
            await writer.WriteAsync(b.CancellationPolicy, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(1, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(b.CancellationPolicyText, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(b.ListingTimeZone, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(b.CheckInTime, NpgsqlDbType.Time, ct);
            await writer.WriteAsync(b.CheckOutTime, NpgsqlDbType.Time, ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(b.ConfirmedAt, NpgsqlDbType.TimestampTz, ct);
            if (b.CheckedInAt.HasValue) await writer.WriteAsync(b.CheckedInAt.Value, NpgsqlDbType.TimestampTz, ct); else await writer.WriteNullAsync(ct);
            if (b.CompletedAt.HasValue) await writer.WriteAsync(b.CompletedAt.Value, NpgsqlDbType.TimestampTz, ct); else await writer.WriteNullAsync(ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteNullAsync(ct);
            await writer.WriteAsync(false, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(b.CreatedAt, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(b.CreatedAt, NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }

    private static async Task CopyCalendarEntriesAsync(NpgsqlConnection conn, IReadOnlyList<SeedCalendarEntryRow> rows, CancellationToken ct)
    {
        await using var writer = await conn.BeginBinaryImportAsync(
            """
            COPY booking.calendar_entries (
                id, listing_id, stay_range, kind, booking_id, reason, is_active, created_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            ct);

        foreach (var c in rows)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(c.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(c.ListingId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(new NpgsqlRange<DateOnly>(c.CheckIn, true, false, c.CheckOut, false, false), NpgsqlDbType.DateRange, ct);
            await writer.WriteAsync(c.Kind, NpgsqlDbType.Varchar, ct);
            if (c.BookingId.HasValue) await writer.WriteAsync(c.BookingId.Value, NpgsqlDbType.Uuid, ct); else await writer.WriteNullAsync(ct);
            if (c.Reason is not null) await writer.WriteAsync(c.Reason, NpgsqlDbType.Varchar, ct); else await writer.WriteNullAsync(ct);
            await writer.WriteAsync(true, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(c.CreatedAt, NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }

    private static async Task CopySearchIndexAsync(NpgsqlConnection conn, IReadOnlyList<SeedListingRow> rows, CancellationToken ct)
    {
        await using var writer = await conn.BeginBinaryImportAsync(
            """
            COPY search.listing_index (
                listing_id, title, slug, location, property_type, room_type,
                max_guests, bedrooms, base_price, currency, avg_rating, rating_count,
                amenity_ids, cover_photo_url, instant_book, updated_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            ct);

        foreach (var r in rows)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(r.Title, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.Slug, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(new Point(r.Longitude, r.Latitude) { SRID = 4326 }, NpgsqlDbType.Geography, ct);
            await writer.WriteAsync(r.PropertyType, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.RoomType, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.MaxGuests, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.Bedrooms, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.BasePrice, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync("USD", NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.AvgRating, NpgsqlDbType.Numeric, ct);
            await writer.WriteAsync(r.RatingCount, NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.AmenityIds, NpgsqlDbType.Array | NpgsqlDbType.Integer, ct);
            await writer.WriteAsync(r.CoverPhotoUrl, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(r.InstantBook, NpgsqlDbType.Boolean, ct);
            await writer.WriteAsync(r.CreatedAt, NpgsqlDbType.TimestampTz, ct);
        }

        await writer.CompleteAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        _logger.Debug("Disposing PostgreSQL bulk writer data source");
        await _dataSource.DisposeAsync();
    }
}
