using System.Data;
using Microsoft.Data.SqlClient;
using Serilog;

namespace StayFlow.Seeder;

public sealed class SqlServerBulkWriter
{
    private readonly string _connectionString;
    private readonly ILogger _logger;

    public SqlServerBulkWriter(string connectionString, ILogger logger)
    {
        _connectionString = connectionString;
        _logger = logger;
    }

    public async Task WriteUsersAsync(IReadOnlyList<SeedUserRow> allUsers, CancellationToken ct)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await BulkInsertAsync(conn, "auth.users", BuildAuthUsersTable(allUsers), ct);
        await BulkInsertAsync(conn, "auth.user_roles", BuildRolesTable(allUsers), ct);
        await BulkInsertAsync(conn, "users.profiles", BuildProfilesTable(allUsers), ct);
        await BulkInsertAsync(conn, "users.user_roles", BuildRolesTable(allUsers), ct);
        await BulkInsertAsync(conn, "users.host_profiles", BuildHostProfilesTable(allUsers.Where(u => u.IsHost)), ct);
        _logger.Information("Seeded {UserCount} users into auth and users schemas", allUsers.Count);
    }

    public async Task WriteListingSideBatchAsync(SeedBatch batch, CancellationToken ct)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        if (batch.Photos.Count > 0)
        {
            await BulkInsertAsync(conn, "media.images", BuildImagesTable(batch.Photos), ct);
            await BulkInsertAsync(conn, "media.image_variants", BuildVariantsTable(batch.Photos), ct);
            await BulkInsertAsync(conn, "media.listing_photos", BuildListingPhotosTable(batch.Photos), ct);
        }

        if (batch.Reviews.Count > 0)
        {
            await BulkInsertAsync(conn, "reviews.reviews", BuildReviewsTable(batch.Reviews), ct);
        }

        var ratedListings = batch.Listings.Where(l => l.RatingCount > 0).ToList();
        if (ratedListings.Count > 0)
        {
            await BulkInsertAsync(conn, "reviews.listing_rating_aggregates", BuildAggregatesTable(ratedListings), ct);
        }
    }

    private static async Task BulkInsertAsync(SqlConnection conn, string destinationTable, DataTable table, CancellationToken ct)
    {
        if (table.Rows.Count == 0)
        {
            return;
        }

        using var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.TableLock, null)
        {
            DestinationTableName = destinationTable,
            BatchSize = 5000,
            BulkCopyTimeout = 120
        };

        foreach (DataColumn col in table.Columns)
        {
            bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
        }

        await bulk.WriteToServerAsync(table, ct);
    }

    private static DataTable BuildAuthUsersTable(IEnumerable<SeedUserRow> users)
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(Guid));
        t.Columns.Add("email", typeof(string));
        t.Columns.Add("password_hash", typeof(string));
        t.Columns.Add("full_name", typeof(string));
        t.Columns.Add("status", typeof(string));
        t.Columns.Add("failed_login_attempts", typeof(int));
        t.Columns.Add("lockout_until", typeof(DateTimeOffset));
        t.Columns.Add("created_at", typeof(DateTimeOffset));
        t.Columns.Add("updated_at", typeof(DateTimeOffset));
        t.Columns.Add("last_login_at", typeof(DateTimeOffset));

        foreach (var u in users)
        {
            t.Rows.Add(u.Id, u.Email, u.PasswordHash, u.FullName, "Active", 0, DBNull.Value, u.CreatedAt, u.CreatedAt, u.CreatedAt);
        }

        return t;
    }

    private static DataTable BuildRolesTable(IEnumerable<SeedUserRow> users)
    {
        var t = new DataTable();
        t.Columns.Add("user_id", typeof(Guid));
        t.Columns.Add("role", typeof(string));

        foreach (var u in users)
        {
            t.Rows.Add(u.Id, "guest");
            if (u.IsHost)
            {
                t.Rows.Add(u.Id, "host");
            }
        }

        return t;
    }

    private static DataTable BuildProfilesTable(IEnumerable<SeedUserRow> users)
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(Guid));
        t.Columns.Add("email", typeof(string));
        t.Columns.Add("full_name", typeof(string));
        t.Columns.Add("phone", typeof(string));
        t.Columns.Add("avatar_url", typeof(string));
        t.Columns.Add("bio", typeof(string));
        t.Columns.Add("is_verified", typeof(bool));
        t.Columns.Add("status", typeof(string));
        t.Columns.Add("created_at", typeof(DateTimeOffset));
        t.Columns.Add("updated_at", typeof(DateTimeOffset));

        foreach (var u in users)
        {
            t.Rows.Add(u.Id, u.Email, u.FullName, u.Phone, u.AvatarUrl, u.Bio, u.IsVerified, "Active", u.CreatedAt, u.CreatedAt);
        }

        return t;
    }

    private static DataTable BuildHostProfilesTable(IEnumerable<SeedUserRow> hosts)
    {
        var t = new DataTable();
        t.Columns.Add("user_id", typeof(Guid));
        t.Columns.Add("about", typeof(string));
        t.Columns.Add("languages", typeof(string));
        t.Columns.Add("response_time_hint", typeof(string));
        t.Columns.Add("work", typeof(string));
        t.Columns.Add("location", typeof(string));
        t.Columns.Add("payout_method_token", typeof(string));
        t.Columns.Add("payout_method_label", typeof(string));
        t.Columns.Add("payout_method_updated_at", typeof(DateTimeOffset));
        t.Columns.Add("created_at", typeof(DateTimeOffset));
        t.Columns.Add("updated_at", typeof(DateTimeOffset));

        foreach (var h in hosts)
        {
            t.Rows.Add(h.Id, h.About, h.LanguagesJson, h.ResponseTimeHint, h.Work, h.CityLocation, h.PayoutToken, h.PayoutLabel, h.CreatedAt, h.CreatedAt, h.CreatedAt);
        }

        return t;
    }

    private static DataTable BuildImagesTable(IEnumerable<SeedPhotoRow> photos)
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(Guid));
        t.Columns.Add("owner_id", typeof(Guid));
        t.Columns.Add("kind", typeof(string));
        t.Columns.Add("original_file_name", typeof(string));
        t.Columns.Add("content_type", typeof(string));
        t.Columns.Add("size_bytes", typeof(long));
        t.Columns.Add("original_object_key", typeof(string));
        t.Columns.Add("created_at", typeof(DateTimeOffset));

        foreach (var p in photos)
        {
            t.Rows.Add(p.ImageId, p.HostId, "ListingPhoto", $"photo-{p.SortOrder}.jpg", "image/jpeg", 125_000L, p.OriginalKey, p.CreatedAt);
        }

        return t;
    }

    private static DataTable BuildVariantsTable(IEnumerable<SeedPhotoRow> photos)
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(Guid));
        t.Columns.Add("image_asset_id", typeof(Guid));
        t.Columns.Add("label", typeof(string));
        t.Columns.Add("width", typeof(int));
        t.Columns.Add("height", typeof(int));
        t.Columns.Add("object_key", typeof(string));

        var idx = 0;
        foreach (var p in photos)
        {
            t.Rows.Add(SeedDatasetGenerator.DeterministicGuid(77, 1, idx++), p.ImageId, "thumbnail", 400, 300, p.ThumbKey);
            t.Rows.Add(SeedDatasetGenerator.DeterministicGuid(77, 2, idx++), p.ImageId, "medium", 1024, 768, p.MediumKey);
            t.Rows.Add(SeedDatasetGenerator.DeterministicGuid(77, 3, idx++), p.ImageId, "large", 1920, 1440, p.LargeKey);
        }

        return t;
    }

    private static DataTable BuildListingPhotosTable(IEnumerable<SeedPhotoRow> photos)
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(Guid));
        t.Columns.Add("listing_id", typeof(Guid));
        t.Columns.Add("host_id", typeof(Guid));
        t.Columns.Add("image_asset_id", typeof(Guid));
        t.Columns.Add("sort_order", typeof(int));
        t.Columns.Add("caption", typeof(string));
        t.Columns.Add("created_at", typeof(DateTimeOffset));
        t.Columns.Add("updated_at", typeof(DateTimeOffset));

        foreach (var p in photos)
        {
            t.Rows.Add(p.ListingPhotoId, p.ListingId, p.HostId, p.ImageId, p.SortOrder, p.Caption, p.CreatedAt, p.CreatedAt);
        }

        return t;
    }

    private static DataTable BuildReviewsTable(IEnumerable<SeedReviewRow> reviews)
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(Guid));
        t.Columns.Add("booking_id", typeof(Guid));
        t.Columns.Add("listing_id", typeof(Guid));
        t.Columns.Add("reviewer_id", typeof(Guid));
        t.Columns.Add("reviewee_id", typeof(Guid));
        t.Columns.Add("direction", typeof(string));
        t.Columns.Add("status", typeof(string));
        t.Columns.Add("overall_rating", typeof(int));
        t.Columns.Add("cleanliness", typeof(int));
        t.Columns.Add("accuracy", typeof(int));
        t.Columns.Add("communication", typeof(int));
        t.Columns.Add("location", typeof(int));
        t.Columns.Add("check_in", typeof(int));
        t.Columns.Add("value", typeof(int));
        t.Columns.Add("comment", typeof(string));
        t.Columns.Add("private_feedback", typeof(string));
        t.Columns.Add("host_response", typeof(string));
        t.Columns.Add("host_responded_at", typeof(DateTimeOffset));
        t.Columns.Add("completed_at_utc", typeof(DateTimeOffset));
        t.Columns.Add("window_closes_at_utc", typeof(DateTimeOffset));
        t.Columns.Add("submitted_at", typeof(DateTimeOffset));
        t.Columns.Add("published_at", typeof(DateTimeOffset));
        t.Columns.Add("moderated_at", typeof(DateTimeOffset));
        t.Columns.Add("moderated_by_admin_id", typeof(Guid));
        t.Columns.Add("moderation_reason", typeof(string));

        foreach (var r in reviews)
        {
            t.Rows.Add(
                r.Id, r.BookingId, r.ListingId, r.ReviewerId, r.RevieweeId,
                "GuestToListing", "Published", r.OverallRating,
                r.Cleanliness, r.Accuracy, r.Communication, r.Location, r.CheckIn, r.Value,
                r.Comment, DBNull.Value, DBNull.Value, DBNull.Value,
                r.CompletedAtUtc, r.CompletedAtUtc.AddDays(14), r.PublishedAt.AddHours(-1), r.PublishedAt,
                DBNull.Value, DBNull.Value, DBNull.Value);
        }

        return t;
    }

    private static DataTable BuildAggregatesTable(IEnumerable<SeedListingRow> listings)
    {
        var t = new DataTable();
        t.Columns.Add("listing_id", typeof(Guid));
        t.Columns.Add("review_count", typeof(int));
        t.Columns.Add("avg_rating", typeof(decimal));
        t.Columns.Add("avg_cleanliness", typeof(decimal));
        t.Columns.Add("avg_accuracy", typeof(decimal));
        t.Columns.Add("avg_communication", typeof(decimal));
        t.Columns.Add("avg_location", typeof(decimal));
        t.Columns.Add("avg_check_in", typeof(decimal));
        t.Columns.Add("avg_value", typeof(decimal));
        t.Columns.Add("stars_1_count", typeof(int));
        t.Columns.Add("stars_2_count", typeof(int));
        t.Columns.Add("stars_3_count", typeof(int));
        t.Columns.Add("stars_4_count", typeof(int));
        t.Columns.Add("stars_5_count", typeof(int));
        t.Columns.Add("updated_at", typeof(DateTimeOffset));

        foreach (var l in listings)
        {
            t.Rows.Add(
                l.Id, l.RatingCount, l.AvgRating, l.AvgRating, l.AvgRating, l.AvgRating, l.AvgRating, l.AvgRating, l.AvgRating,
                l.Stars1, l.Stars2, l.Stars3, l.Stars4, l.Stars5, l.CreatedAt);
        }

        return t;
    }
}
