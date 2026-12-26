using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StayFlow.Api.Infrastructure.Idempotency;
using StayFlow.IntegrationTests.Fixtures;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class BookingConcurrencyIntegrationTests : IDisposable
{
    private readonly PostgresContainerFixture _postgres;
    private readonly StayFlowApiFactory _factory;

    public BookingConcurrencyIntegrationTests(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
        _factory = new StayFlowApiFactory(postgres);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Fifty_parallel_booking_requests_for_same_dates_allow_exactly_one_success_and_49_conflicts()
    {
        var listingId = await SeedPublishedListingWithPricingAsync();

        var tasks = Enumerable.Range(0, 50).Select(async _ =>
        {
            var guestId = Guid.NewGuid();
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, guestId.ToString());
            client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest");

            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/bookings");
            req.Headers.Add(IdempotencyMiddleware.IdempotencyKeyHeader, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new
            {
                listing_id = listingId,
                check_in = "2027-08-10",
                check_out = "2027-08-15",
                guests = new { adults = 2, children = 0, infants = 0 },
                message_to_host = "Parallel booking test"
            });

            return await client.SendAsync(req);
        });

        var responses = await Task.WhenAll(tasks);

        var createdCount = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(1, createdCount);
        Assert.Equal(49, conflictCount);

        await using var bookingDb = _postgres.CreateBookingDbContext();
        var activeEntries = await bookingDb.CalendarEntries
            .Where(e => e.ListingId == listingId && e.IsActive)
            .CountAsync();
        Assert.Equal(1, activeEntries);
    }

    [Fact]
    public async Task Partial_overlap_returns_409_and_adjacent_checkout_equals_checkin_succeeds()
    {
        var listingId = await SeedPublishedListingWithPricingAsync();

        // First booking [2027-09-10, 2027-09-15) -> 201
        var r1 = await SendBookingAsync(listingId, "2027-09-10", "2027-09-15");
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);

        // Partial overlap [2027-09-13, 2027-09-18) -> 409
        var rOverlap = await SendBookingAsync(listingId, "2027-09-13", "2027-09-18");
        Assert.Equal(HttpStatusCode.Conflict, rOverlap.StatusCode);

        // Adjacent check-in == previous check-out [2027-09-15, 2027-09-20) -> 201
        var rAdjacent = await SendBookingAsync(listingId, "2027-09-15", "2027-09-20");
        Assert.Equal(HttpStatusCode.Created, rAdjacent.StatusCode);
    }

    private async Task<HttpResponseMessage> SendBookingAsync(Guid listingId, string checkIn, string checkOut)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/bookings");
        req.Headers.Add(IdempotencyMiddleware.IdempotencyKeyHeader, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new
        {
            listing_id = listingId,
            check_in = checkIn,
            check_out = checkOut,
            guests = new { adults = 2, children = 0, infants = 0 }
        });

        return await client.SendAsync(req);
    }

    private async Task<Guid> SeedPublishedListingWithPricingAsync()
    {
        var hostId = Guid.NewGuid();
        using var hostClient = _factory.CreateClient();
        hostClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, hostId.ToString());
        hostClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest,host");

        var createListing = await hostClient.PostAsJsonAsync("/api/host/listings", new
        {
            title = "Concurrency Villa",
            description = new string('x', 80),
            property_type = "villa",
            room_type = "entire_place",
            max_guests = 4,
            bedrooms = 2,
            beds = 2,
            bathrooms = 2,
            address = new { line1 = "1 Nile", city = "Cairo", region = "Cairo", country = "EG", postal_code = "11511" },
            location = new { lat = 30.0444, lng = 31.2357 },
            time_zone = "Africa/Cairo",
            house_rules = new { smoking = false, pets = false, parties = false, quiet_hours = "22:00-08:00" },
            cancellation_policy = "moderate"
        });
        Assert.Equal(HttpStatusCode.Created, createListing.StatusCode);
        var listingId = (await createListing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var pricing = await hostClient.PutAsJsonAsync($"/api/host/listings/{listingId}/pricing", new
        {
            base_price = 10000,
            weekend_price = 12000,
            currency = "USD",
            cleaning_fee = 2000,
            weekly_discount_percent = 10,
            monthly_discount_percent = 20
        });
        Assert.Equal(HttpStatusCode.OK, pricing.StatusCode);

        // Mark published directly in DB for the concurrency fixture (bypasses 5-photo upload boilerplate)
        await using var listingsDb = _postgres.CreateListingsDbContext();
        var listing = await listingsDb.Listings.FirstAsync(l => l.Id == listingId);
        listing.Publish(DateTimeOffset.UtcNow);
        await listingsDb.SaveChangesAsync();

        return listingId;
    }
}
