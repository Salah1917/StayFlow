using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StayFlow.Api.Infrastructure.Idempotency;
using StayFlow.IntegrationTests.Fixtures;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class PaymentsIntegrationTests : IDisposable
{
    private readonly PostgresContainerFixture _postgres;
    private readonly StayFlowApiFactory _factory;

    public PaymentsIntegrationTests(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
        _factory = new StayFlowApiFactory(postgres);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Checkout_and_Stripe_webhook_deduplication_work_end_to_end()
    {
        var hostId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var otherGuestId = Guid.NewGuid();

        using var hostClient = _factory.CreateClient();
        hostClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, hostId.ToString());
        hostClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest,host");

        var createListing = await hostClient.PostAsJsonAsync("/api/host/listings", new
        {
            title = "Payment Test Villa",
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

        await hostClient.PutAsJsonAsync($"/api/host/listings/{listingId}/pricing", new
        {
            base_price = 10000,
            weekend_price = 12000,
            currency = "USD",
            cleaning_fee = 2000,
            weekly_discount_percent = 10,
            monthly_discount_percent = 20
        });

        await using (var listingsDb = _postgres.CreateListingsDbContext())
        {
            var listing = await listingsDb.Listings.FirstAsync(l => l.Id == listingId);
            listing.Publish(DateTimeOffset.UtcNow);
            await listingsDb.SaveChangesAsync();
        }

        // Guest creates booking hold
        using var guestClient = _factory.CreateClient();
        guestClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, guestId.ToString());
        guestClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest");

        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/bookings");
        bookReq.Headers.Add(IdempotencyMiddleware.IdempotencyKeyHeader, Guid.NewGuid().ToString("N"));
        bookReq.Content = JsonContent.Create(new
        {
            listing_id = listingId,
            check_in = "2027-10-01",
            check_out = "2027-10-04",
            guests = new { adults = 2, children = 0, infants = 0 }
        });
        var bookResp = await guestClient.SendAsync(bookReq);
        Assert.Equal(HttpStatusCode.Created, bookResp.StatusCode);
        var bookingId = (await bookResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // Another user attempting checkout gets 403
        using var otherClient = _factory.CreateClient();
        otherClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, otherGuestId.ToString());
        otherClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest");
        var forbiddenCheckout = await otherClient.PostAsJsonAsync("/api/payments/checkout", new { booking_id = bookingId });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCheckout.StatusCode);

        // Booking owner checks out -> 200 { client_secret, payment_intent_id }
        var checkoutResp = await guestClient.PostAsJsonAsync("/api/payments/checkout", new { booking_id = bookingId });
        Assert.Equal(HttpStatusCode.OK, checkoutResp.StatusCode);
        var checkoutJson = await checkoutResp.Content.ReadFromJsonAsync<JsonElement>();
        var paymentIntentId = checkoutJson.GetProperty("payment_intent_id").GetString()!;

        // Webhook with invalid signature -> 400
        using var webhookClient = _factory.CreateClient();
        using var badWhReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/webhook");
        badWhReq.Headers.Add("Stripe-Signature", "invalid");
        badWhReq.Content = new StringContent(
            $"{{\"event_id\":\"evt_bad\",\"type\":\"payment_intent.succeeded\",\"payment_intent_id\":\"{paymentIntentId}\"}}",
            Encoding.UTF8,
            "application/json");
        var badWhResp = await webhookClient.SendAsync(badWhReq);
        Assert.Equal(HttpStatusCode.BadRequest, badWhResp.StatusCode);

        // Valid webhook -> 200 processed=true, duplicate -> 200 duplicate=true
        var webhookPayload = $"{{\"event_id\":\"evt_ok_1\",\"type\":\"payment_intent.succeeded\",\"payment_intent_id\":\"{paymentIntentId}\"}}";
        var wh1 = await webhookClient.PostAsync("/api/payments/webhook", new StringContent(webhookPayload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, wh1.StatusCode);

        var whDup = await webhookClient.PostAsync("/api/payments/webhook", new StringContent(webhookPayload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, whDup.StatusCode);
        var whDupJson = await whDup.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(whDupJson.GetProperty("duplicate").GetBoolean());

        // Host earnings endpoint shows pending funds
        var earningsResp = await hostClient.GetAsync("/api/host/earnings");
        Assert.Equal(HttpStatusCode.OK, earningsResp.StatusCode);
        var earningsJson = await earningsResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(earningsJson.GetProperty("pending").GetInt64() > 0);
    }
}
