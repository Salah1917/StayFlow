using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StayFlow.Api.Infrastructure.Idempotency;
using StayFlow.IntegrationTests.Fixtures;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class ApiFoundationIntegrationTests : IDisposable
{
    private readonly PostgresContainerFixture _postgres;
    private readonly StayFlowApiFactory _factory;

    public ApiFoundationIntegrationTests(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
        _factory = new StayFlowApiFactory(postgres);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Health_and_root_endpoints_return_200_with_correlation_id()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Request-Id", "trace-foundation-1");

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("trace-foundation-1", health.Headers.GetValues("X-Request-Id").Single());

        var root = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        var rootJson = await root.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("StayFlow API", rootJson.GetProperty("service").GetString());
    }

    [Fact]
    public async Task Admin_outbox_endpoints_require_admin_and_replay_dead_lettered_message()
    {
        var msgId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var db = _postgres.CreateInfraDbContext())
        {
            var message = OutboxMessage.Create(
                msgId,
                "StayFlow.Tests.SampleEvent",
                "{\"booking_id\":\"123\"}",
                now.AddMinutes(-10),
                correlationId: "corr-outbox");
            message.RecordFailure("fatal error", now.AddMinutes(-5), maxRetries: 1);
            await db.OutboxMessages.AddAsync(message);
            await db.SaveChangesAsync();
        }

        using var unauthenticatedClient = _factory.CreateClient();
        var unauthResponse = await unauthenticatedClient.GetAsync("/api/admin/outbox/dead-lettered");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        using var guestClient = _factory.CreateClient();
        guestClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString());
        guestClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest");
        var forbiddenResponse = await guestClient.GetAsync("/api/admin/outbox/dead-lettered");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, Guid.NewGuid().ToString());
        adminClient.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "admin");

        var listResponse = await adminClient.GetAsync("/api/admin/outbox/dead-lettered?page=1&page_size=10");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listJson = await listResponse.Content.ReadFromJsonAsync<JsonElement>();
        var items = listJson.GetProperty("items").EnumerateArray().ToArray();
        Assert.Contains(items, item => item.GetProperty("id").GetGuid() == msgId);

        var replayResponse = await adminClient.PostAsync($"/api/admin/outbox/{msgId}/replay", content: null);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        var replayJson = await replayResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(msgId, replayJson.GetProperty("id").GetGuid());
        Assert.Equal("pending", replayJson.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(replayJson.GetProperty("job_id").GetString()));

        await using (var db = _postgres.CreateInfraDbContext())
        {
            var updated = await db.OutboxMessages.FindAsync(msgId);
            Assert.NotNull(updated);
            Assert.Equal(OutboxMessageStatus.Pending, updated!.Status);
            Assert.Equal(0, updated.RetryCount);
            Assert.Null(updated.LastError);
            Assert.Null(updated.DeadLetteredAt);
        }
    }

    [Fact]
    public async Task Idempotency_middleware_persists_in_postgres_replays_and_rejects_mismatches()
    {
        var userId = Guid.NewGuid().ToString();
        var key = Guid.NewGuid().ToString("N");

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, userId);
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, "guest");

        // Missing header -> 400
        var missingKeyResponse = await client.PostAsJsonAsync("/api/_test/idempotent", new { item_name = "villa" });
        Assert.Equal(HttpStatusCode.BadRequest, missingKeyResponse.StatusCode);

        // First request -> 201
        using var firstReq = new HttpRequestMessage(HttpMethod.Post, "/api/_test/idempotent");
        firstReq.Headers.Add(IdempotencyMiddleware.IdempotencyKeyHeader, key);
        firstReq.Content = JsonContent.Create(new { item_name = "villa" });
        var firstResp = await client.SendAsync(firstReq);
        Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);
        var firstBody = await firstResp.Content.ReadAsStringAsync();

        // Identical retry -> 201 replayed with identical body
        using var retryReq = new HttpRequestMessage(HttpMethod.Post, "/api/_test/idempotent");
        retryReq.Headers.Add(IdempotencyMiddleware.IdempotencyKeyHeader, key);
        retryReq.Content = JsonContent.Create(new { item_name = "villa" });
        var retryResp = await client.SendAsync(retryReq);
        Assert.Equal(HttpStatusCode.Created, retryResp.StatusCode);
        Assert.Equal("true", retryResp.Headers.GetValues(IdempotencyMiddleware.ReplayedHeader).Single());
        var retryBody = await retryResp.Content.ReadAsStringAsync();
        Assert.Equal(firstBody, retryBody);

        // Different payload with same key -> 422
        using var mismatchReq = new HttpRequestMessage(HttpMethod.Post, "/api/_test/idempotent");
        mismatchReq.Headers.Add(IdempotencyMiddleware.IdempotencyKeyHeader, key);
        mismatchReq.Content = JsonContent.Create(new { item_name = "cabin" });
        var mismatchResp = await client.SendAsync(mismatchReq);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchResp.StatusCode);
    }
}
