using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StayFlow.Api.Infrastructure.Persistence;
using StayFlow.SharedKernel.Idempotency;

namespace StayFlow.IntegrationTests.Fixtures;

public sealed class StayFlowApiFactory : WebApplicationFactory<Program>
{
    private readonly PostgresContainerFixture _postgres;

    public StayFlowApiFactory(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<InfraDbContext>(options =>
                options.UseNpgsql(
                    _postgres.ConnectionString,
                    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InfraDbContext.SchemaName)));

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName,
                    _ => { });

            services.AddControllers()
                .AddApplicationPart(typeof(TestIdempotentController).Assembly);
        });
    }
}

internal sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "TestAuth";
    public const string UserIdHeader = "X-Test-UserId";
    public const string RolesHeader = "X-Test-Roles";

    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserIdHeader, out var rawUserId)
            || string.IsNullOrWhiteSpace(rawUserId))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim>
        {
            new("user_id", rawUserId.ToString()),
            new("sub", rawUserId.ToString())
        };

        if (Request.Headers.TryGetValue(RolesHeader, out var rawRoles))
        {
            foreach (var role in rawRoles.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                claims.Add(new Claim("role", role));
            }
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

[ApiController]
[Route("api/_test")]
public sealed class TestIdempotentController : ControllerBase
{
    private static int _counter;

    [HttpPost("idempotent")]
    [RequiresIdempotency]
    public IActionResult Create([FromBody] TestIdempotentRequest request)
    {
        var count = Interlocked.Increment(ref _counter);
        return Created($"/api/_test/idempotent/{count}", new { execution_number = count, item_name = request.ItemName });
    }
}

public sealed record TestIdempotentRequest(string ItemName);
