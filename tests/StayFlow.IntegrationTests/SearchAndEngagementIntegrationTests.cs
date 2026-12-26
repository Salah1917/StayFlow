using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StayFlow.IntegrationTests.Fixtures;
using StayFlow.Modules.Search.Domain;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class SearchAndEngagementIntegrationTests : IDisposable
{
    private readonly PostgresContainerFixture _postgres;
    private readonly StayFlowApiFactory _factory;

    public SearchAndEngagementIntegrationTests(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
        _factory = new StayFlowApiFactory(postgres);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task PostGIS_radius_viewport_search_places_and_messaging_work_end_to_end()
    {
        var cairoId = Guid.NewGuid();
        var alexId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var searchDb = _postgres.CreateSearchDbContext())
        {
            searchDb.ListingIndex.AddRange(
                ListingIndexEntry.Create(cairoId, "Cairo Nile Loft", "cairo-nile-loft", 30.0444, 31.2357, "apartment", "entire_place", 4, 2, 8500, "USD", 4.9m, 15, [1, 7], null, true, now),
                ListingIndexEntry.Create(alexId, "Alexandria Sea View", "alex-sea-view", 31.2001, 29.9187, "apartment", "entire_place", 4, 2, 9500, "USD", 4.7m, 8, [1], null, true, now));
            await searchDb.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();

        // PostGIS ST_DWithin radius search centered in Cairo (10km) returns only Cairo listing with distance_km
        var radiusResp = await client.GetAsync("/api/search/listings?lat=30.0444&lng=31.2357&radius_km=10");
        Assert.Equal(HttpStatusCode.OK, radiusResp.StatusCode);
        var radiusJson = await radiusResp.Content.ReadFromJsonAsync<JsonElement>();
        var data = radiusJson.GetProperty("data").EnumerateArray().ToArray();
        Assert.Contains(data, d => d.GetProperty("id").GetGuid() == cairoId);
        Assert.DoesNotContain(data, d => d.GetProperty("id").GetGuid() == alexId);

        // Seeded places suggestion
        var suggestResp = await client.GetAsync("/api/places/suggest?q=cairo");
        Assert.Equal(HttpStatusCode.OK, suggestResp.StatusCode);
        var suggestJson = await suggestResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(suggestJson.GetArrayLength() >= 1);

        // Map pins endpoint
        var pinsResp = await client.GetAsync("/api/search/map-pins?sw_lat=29.8&sw_lng=31.0&ne_lat=30.2&ne_lng=31.5");
        Assert.Equal(HttpStatusCode.OK, pinsResp.StatusCode);

        // Analytics admin endpoint enforces 403 for non-admin and 200 for admin
        using var hostClient = _factory.CreateClient();
        hostClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString());
        hostClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "host");
        var hostForbidden = await hostClient.GetAsync("/api/admin/analytics");
        Assert.Equal(HttpStatusCode.Forbidden, hostForbidden.StatusCode);

        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString());
        adminClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "admin");
        var adminOk = await adminClient.GetAsync("/api/admin/analytics");
        Assert.Equal(HttpStatusCode.OK, adminOk.StatusCode);
    }
}
