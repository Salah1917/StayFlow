using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StayFlow.IntegrationTests.Fixtures;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.Modules.Listings.Domain;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class BookingExclusionConstraintTests : IDisposable
{
    private readonly PostgresContainerFixture _postgres;
    private readonly StayFlowApiFactory _factory;

    public BookingExclusionConstraintTests(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
        _factory = new StayFlowApiFactory(postgres);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Postgres_exclusion_constraint_rejects_overlapping_dates_and_allows_adjacent_half_open_ranges()
    {
        var listingId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using var db = _postgres.CreateBookingDbContext();

        // Insert active booking [2027-06-10, 2027-06-15)
        db.CalendarEntries.Add(CalendarEntry.CreateGuestBooking(
            listingId,
            Guid.NewGuid(),
            new DateOnly(2027, 6, 10),
            new DateOnly(2027, 6, 15),
            now));
        await db.SaveChangesAsync();

        // Overlapping range [2027-06-14, 2027-06-18) must fail with SQLSTATE 23P01
        await using (var conflictDb = _postgres.CreateBookingDbContext())
        {
            conflictDb.CalendarEntries.Add(CalendarEntry.CreateHostBlock(
                listingId,
                new DateOnly(2027, 6, 14),
                new DateOnly(2027, 6, 18),
                "conflict",
                now));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => conflictDb.SaveChangesAsync());
            var pg = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal(PostgresErrorCodes.ExclusionViolation, pg.SqlState);
        }

        // Adjacent range [2027-06-15, 2027-06-20) must succeed because daterange is half-open [)
        db.CalendarEntries.Add(CalendarEntry.CreateGuestBooking(
            listingId,
            Guid.NewGuid(),
            new DateOnly(2027, 6, 15),
            new DateOnly(2027, 6, 20),
            now));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Listings_PostGIS_geography_and_seeded_amenities_and_host_blocks_work_end_to_end()
    {
        var hostId = Guid.NewGuid();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, hostId.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest,host");

        // Amenities seeded by migration
        var amenitiesResp = await client.GetAsync("/api/amenities");
        Assert.Equal(HttpStatusCode.OK, amenitiesResp.StatusCode);
        var groups = await amenitiesResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(4, groups.GetArrayLength());

        // Create listing in Cairo (PostGIS Point SRID 4326)
        var createResp = await client.PostAsJsonAsync("/api/host/listings", new
        {
            title = "Zamalek River View",
            description = new string('x', 80),
            property_type = "apartment",
            room_type = "entire_place",
            max_guests = 4,
            bedrooms = 2,
            beds = 2,
            bathrooms = 1.5,
            address = new { line1 = "12 Brazil St", city = "Cairo", region = "Cairo", country = "EG", postal_code = "11211" },
            location = new { lat = 30.0444, lng = 31.2357 },
            time_zone = "Africa/Cairo",
            amenity_ids = new[] { 1, 7, 11 },
            house_rules = new { smoking = false, pets = false, parties = false, quiet_hours = "22:00-08:00" },
            cancellation_policy = "moderate"
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var listingJson = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        var listingId = listingJson.GetProperty("id").GetGuid();

        // Host block [2027-07-01, 2027-07-05) -> 201, overlapping [2027-07-03, 2027-07-08) -> 409
        var blockResp = await client.PostAsJsonAsync($"/api/host/listings/{listingId}/blocks", new
        {
            from = "2027-07-01",
            to = "2027-07-05",
            reason = "maintenance"
        });
        Assert.Equal(HttpStatusCode.Created, blockResp.StatusCode);
        var blockId = (await blockResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var conflictBlockResp = await client.PostAsJsonAsync($"/api/host/listings/{listingId}/blocks", new
        {
            from = "2027-07-03",
            to = "2027-07-08",
            reason = "overlap"
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictBlockResp.StatusCode);

        // Delete block -> 204, then re-blocking succeeds
        var delResp = await client.DeleteAsync($"/api/host/listings/{listingId}/blocks/{blockId}");
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

        var reblockResp = await client.PostAsJsonAsync($"/api/host/listings/{listingId}/blocks", new
        {
            from = "2027-07-03",
            to = "2027-07-08",
            reason = "now free"
        });
        Assert.Equal(HttpStatusCode.Created, reblockResp.StatusCode);
    }
}
