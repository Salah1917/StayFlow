using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Api.Infrastructure.Idempotency;
using StayFlow.SharedKernel.Idempotency;
using StayFlow.SharedKernel.Identity;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Api;

public sealed class IdempotencyMiddlewareTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Passes_through_when_endpoint_lacks_RequiresIdempotencyAttribute()
    {
        var executed = false;
        var middleware = new IdempotencyMiddleware(
            ctx =>
            {
                executed = true;
                ctx.Response.StatusCode = StatusCodes.Status200OK;
                return Task.CompletedTask;
            },
            NullLogger<IdempotencyMiddleware>.Instance);

        var context = CreateHttpContext("POST", "/api/bookings", "{\"x\":1}", hasAttribute: false);

        await middleware.InvokeAsync(
            context,
            Substitute.For<IIdempotencyStore>(),
            Substitute.For<IIdempotencyLock>(),
            CreateCurrentUser(Guid.NewGuid()),
            CreateClock());

        Assert.True(executed);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Returns_400_when_IdempotencyKey_header_is_missing()
    {
        var executed = false;
        var middleware = new IdempotencyMiddleware(
            _ =>
            {
                executed = true;
                return Task.CompletedTask;
            },
            NullLogger<IdempotencyMiddleware>.Instance);

        var context = CreateHttpContext("POST", "/api/bookings", "{\"x\":1}", hasAttribute: true);

        await middleware.InvokeAsync(
            context,
            Substitute.For<IIdempotencyStore>(),
            Substitute.For<IIdempotencyLock>(),
            CreateCurrentUser(Guid.NewGuid()),
            CreateClock());

        Assert.False(executed);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }

    [Fact]
    public async Task Returns_409_with_RetryAfter_when_lock_is_held_by_concurrent_request()
    {
        var store = Substitute.For<IIdempotencyStore>();
        var idempotencyLock = Substitute.For<IIdempotencyLock>();
        idempotencyLock.TryAcquireAsync(Arg.Any<string>(), "key-1", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns((IIdempotencyLockHandle?)null);

        var middleware = new IdempotencyMiddleware(
            _ => Task.CompletedTask,
            NullLogger<IdempotencyMiddleware>.Instance);

        var context = CreateHttpContext("POST", "/api/bookings", "{\"x\":1}", hasAttribute: true, idempotencyKey: "key-1");

        await middleware.InvokeAsync(
            context,
            store,
            idempotencyLock,
            CreateCurrentUser(Guid.NewGuid()),
            CreateClock());

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.Equal("2", context.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task First_request_saves_response_and_replays_identical_retry_without_reexecuting()
    {
        var userId = Guid.NewGuid();
        IdempotencyRecord? savedRecord = null;
        var store = Substitute.For<IIdempotencyStore>();
        store.GetAsync(userId.ToString("N"), "key-2", Arg.Any<CancellationToken>())
            .Returns(_ => savedRecord);
        store.When(s => s.SaveAsync(Arg.Any<IdempotencyRecord>(), Arg.Any<CancellationToken>()))
            .Do(call => savedRecord = call.Arg<IdempotencyRecord>());

        var lockHandle = Substitute.For<IIdempotencyLockHandle>();
        var idempotencyLock = Substitute.For<IIdempotencyLock>();
        idempotencyLock.TryAcquireAsync(userId.ToString("N"), "key-2", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(lockHandle);

        var executions = 0;
        var middleware = new IdempotencyMiddleware(
            async ctx =>
            {
                executions++;
                ctx.Response.StatusCode = StatusCodes.Status201Created;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync("{\"booking_id\":\"abc\"}");
            },
            NullLogger<IdempotencyMiddleware>.Instance);

        // First call
        var firstContext = CreateHttpContext("POST", "/api/bookings", "{\"listing_id\":1}", hasAttribute: true, idempotencyKey: "key-2");
        await middleware.InvokeAsync(firstContext, store, idempotencyLock, CreateCurrentUser(userId), CreateClock());

        Assert.Equal(1, executions);
        Assert.Equal(StatusCodes.Status201Created, firstContext.Response.StatusCode);
        Assert.NotNull(savedRecord);
        await lockHandle.Received(1).DisposeAsync();

        // Identical retry
        var retryContext = CreateHttpContext("POST", "/api/bookings", "{\"listing_id\":1}", hasAttribute: true, idempotencyKey: "key-2");
        await middleware.InvokeAsync(retryContext, store, idempotencyLock, CreateCurrentUser(userId), CreateClock());

        Assert.Equal(1, executions);
        Assert.Equal(StatusCodes.Status201Created, retryContext.Response.StatusCode);
        Assert.Equal("true", retryContext.Response.Headers[IdempotencyMiddleware.ReplayedHeader].ToString());

        retryContext.Response.Body.Position = 0;
        var bodyText = await new StreamReader(retryContext.Response.Body).ReadToEndAsync();
        Assert.Equal("{\"booking_id\":\"abc\"}", bodyText);
    }

    [Fact]
    public async Task Returns_422_when_same_key_is_reused_with_different_payload()
    {
        var userId = Guid.NewGuid();
        IdempotencyRecord? savedRecord = null;
        var store = Substitute.For<IIdempotencyStore>();
        store.GetAsync(userId.ToString("N"), "key-3", Arg.Any<CancellationToken>())
            .Returns(_ => savedRecord);
        store.When(s => s.SaveAsync(Arg.Any<IdempotencyRecord>(), Arg.Any<CancellationToken>()))
            .Do(call => savedRecord = call.Arg<IdempotencyRecord>());

        var idempotencyLock = Substitute.For<IIdempotencyLock>();
        idempotencyLock.TryAcquireAsync(userId.ToString("N"), "key-3", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Substitute.For<IIdempotencyLockHandle>());

        var middleware = new IdempotencyMiddleware(
            async ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status201Created;
                await ctx.Response.WriteAsync("{\"ok\":true}");
            },
            NullLogger<IdempotencyMiddleware>.Instance);

        var firstContext = CreateHttpContext("POST", "/api/bookings", "{\"nights\":2}", hasAttribute: true, idempotencyKey: "key-3");
        await middleware.InvokeAsync(firstContext, store, idempotencyLock, CreateCurrentUser(userId), CreateClock());

        var mismatchContext = CreateHttpContext("POST", "/api/bookings", "{\"nights\":5}", hasAttribute: true, idempotencyKey: "key-3");
        await middleware.InvokeAsync(mismatchContext, store, idempotencyLock, CreateCurrentUser(userId), CreateClock());

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, mismatchContext.Response.StatusCode);
    }

    [Fact]
    public async Task Does_not_persist_500_responses_so_client_can_retry()
    {
        var userId = Guid.NewGuid();
        var store = Substitute.For<IIdempotencyStore>();
        var lockHandle = Substitute.For<IIdempotencyLockHandle>();
        var idempotencyLock = Substitute.For<IIdempotencyLock>();
        idempotencyLock.TryAcquireAsync(userId.ToString("N"), "key-500", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(lockHandle);

        var middleware = new IdempotencyMiddleware(
            ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
                return Task.CompletedTask;
            },
            NullLogger<IdempotencyMiddleware>.Instance);

        var context = CreateHttpContext("POST", "/api/bookings", "{\"x\":1}", hasAttribute: true, idempotencyKey: "key-500");
        await middleware.InvokeAsync(context, store, idempotencyLock, CreateCurrentUser(userId), CreateClock());

        await store.DidNotReceive().SaveAsync(Arg.Any<IdempotencyRecord>(), Arg.Any<CancellationToken>());
        await lockHandle.Received(1).DisposeAsync();
    }

    private static DefaultHttpContext CreateHttpContext(
        string method,
        string path,
        string body,
        bool hasAttribute,
        string? idempotencyKey = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Response.Body = new MemoryStream();

        if (idempotencyKey is not null)
        {
            context.Request.Headers[IdempotencyMiddleware.IdempotencyKeyHeader] = idempotencyKey;
        }

        if (hasAttribute)
        {
            var metadata = new EndpointMetadataCollection(new RequiresIdempotencyAttribute());
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "test"));
        }

        return context;
    }

    private static ICurrentUser CreateCurrentUser(Guid userId)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(userId);
        return user;
    }

    private static IClock CreateClock()
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        return clock;
    }
}
