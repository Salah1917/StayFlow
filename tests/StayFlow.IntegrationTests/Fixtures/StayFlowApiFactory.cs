using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using StayFlow.Api.Infrastructure.Listings;
using StayFlow.Api.Infrastructure.Notifications;
using StayFlow.Api.Infrastructure.Observability;
using StayFlow.Api.Infrastructure.Persistence;
using StayFlow.Modules.Analytics;
using StayFlow.Modules.Analytics.Data;
using StayFlow.Modules.Analytics.Services;
using StayFlow.Modules.Auth;
using StayFlow.Modules.Auth.Data;
using StayFlow.Modules.Auth.Events;
using StayFlow.Modules.Auth.Security;
using StayFlow.Modules.Auth.Services;
using StayFlow.Modules.Booking;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.Modules.Booking.Services;
using StayFlow.Modules.Listings;
using StayFlow.Modules.Listings.Authorization;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Services;
using StayFlow.Modules.Media;
using StayFlow.Modules.Media.Data;
using StayFlow.Modules.Media.Services;
using StayFlow.Modules.Messaging;
using StayFlow.Modules.Messaging.Data;
using StayFlow.Modules.Messaging.Services;
using StayFlow.Modules.Notifications;
using StayFlow.Modules.Notifications.Data;
using StayFlow.Modules.Notifications.Services;
using StayFlow.Modules.Payments;
using StayFlow.Modules.Payments.Data;
using StayFlow.Modules.Payments.Services;
using StayFlow.Modules.Reviews;
using StayFlow.Modules.Reviews.Data;
using StayFlow.Modules.Reviews.Services;
using StayFlow.Modules.Search;
using StayFlow.Modules.Search.Data;
using StayFlow.Modules.Search.Services;
using StayFlow.Modules.Users;
using StayFlow.Modules.Users.Data;
using StayFlow.Modules.Users.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Idempotency;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Payments;
using StayFlow.SharedKernel.Reviews;
using StayFlow.SharedKernel.Search;
using StayFlow.SharedKernel.Users;

namespace StayFlow.IntegrationTests.Fixtures;

public sealed class StayFlowApiFactory : WebApplicationFactory<Program>
{
    private const string TestJwtSecret = "integration-test-super-secret-signing-key-32-bytes";
    private readonly PostgresContainerFixture _postgres;
    private readonly string _inMemoryPrefix = Guid.NewGuid().ToString("N");

    public OtpCapture Otps { get; } = new();

    public StayFlowApiFactory(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = TestJwtSecret,
                ["Jwt:Issuer"] = "StayFlow",
                ["Jwt:Audience"] = "StayFlow",
                ["Jwt:AccessTokenExpiryMinutes"] = "15",
                ["Jwt:RefreshTokenExpiryDays"] = "7"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<InfraDbContext>(options =>
                options.UseNpgsql(
                    _postgres.ConnectionString,
                    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InfraDbContext.SchemaName)));

            // Auth module (InMemory SQL Server stand-in for Testing)
            services.AddDbContext<AuthDbContext>(options => options.UseInMemoryDatabase($"Auth_{_inMemoryPrefix}"));
            services.Configure<AuthJwtOptions>(opts =>
            {
                opts.Secret = TestJwtSecret;
                opts.Issuer = "StayFlow";
                opts.Audience = "StayFlow";
                opts.AccessTokenExpiryMinutes = 15;
                opts.RefreshTokenExpiryDays = 7;
            });
            services.AddSingleton<TokenHasher>();
            services.AddSingleton<AccessTokenService>();
            services.AddScoped<AuthManager>();
            services.AddScoped<IAuthApi>(sp => sp.GetRequiredService<AuthManager>());
            services.AddScoped<IUserAccountManager, AuthAccountManager>();

            // Users module
            services.AddDbContext<UsersDbContext>(options => options.UseInMemoryDatabase($"Users_{_inMemoryPrefix}"));
            services.AddMemoryCache();
            services.AddSingleton<UserMeCache>();
            services.AddSingleton<HostProfileCache>();
            services.AddScoped<IUsersRepository, UsersRepository>();
            services.AddScoped<UsersManager>();
            services.AddScoped<IUsersApi>(sp => sp.GetRequiredService<UsersManager>());
            services.AddScoped<IUserProfileSnapshotProvider, UsersProfileSnapshotProvider>();
            services.AddScoped<IHostListingsProvider, NullHostListingsProvider>();
            services.AddScoped<IHostResponseStatsProvider, NullHostResponseStatsProvider>();
            services.AddScoped<IPayoutProvider, FakePayoutProvider>();

            // Media module
            services.AddDbContext<MediaDbContext>(options => options.UseInMemoryDatabase($"Media_{_inMemoryPrefix}"));
            services.AddSingleton<IObjectStorage, InMemoryObjectStorage>();
            services.AddSingleton<IFileValidator, FileValidator>();
            services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
            services.AddScoped<IMediaRepository, MediaRepository>();
            services.AddScoped<MediaManager>();
            services.AddScoped<IMediaApi>(sp => sp.GetRequiredService<MediaManager>());

            // Listings & Booking modules (real PostgreSQL + PostGIS Testcontainer)
            services.AddDbContext<ListingsDbContext>(options =>
                options.UseNpgsql(
                    _postgres.ConnectionString,
                    npgsql =>
                    {
                        npgsql.UseNetTopologySuite();
                        npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ListingsDbContext.SchemaName);
                    }));
            services.AddSingleton<AmenitiesCache>();
            services.AddSingleton<PublicListingCache>();
            services.AddSingleton<IAuthorizationHandler, ListingOwnerAuthorizationHandler>();
            services.AddScoped<IListingsRepository, ListingsRepository>();
            services.AddScoped<ListingsManager>();
            services.AddScoped<IListingsApi>(sp => sp.GetRequiredService<ListingsManager>());
            services.AddScoped<IListingLookupProvider, ListingsLookupProvider>();
            services.AddScoped<IListingMediaGuard, ListingsMediaGuard>();
            services.AddScoped<IHostListingsProvider, ListingsHostListingsProvider>();
            services.AddScoped<IListingPhotosProvider, MediaListingPhotosProvider>();
            services.AddScoped<IHostSummaryProvider, UsersHostSummaryProvider>();

            // Search module (real PostgreSQL + PostGIS)
            services.AddDbContext<SearchDbContext>(options =>
                options.UseNpgsql(
                    _postgres.ConnectionString,
                    npgsql =>
                    {
                        npgsql.UseNetTopologySuite();
                        npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SearchDbContext.SchemaName);
                    }));
            services.AddScoped<IGeocodingService, SeededPlacesGeocodingService>();
            services.AddScoped<SearchManager>();
            services.AddScoped<ISearchApi>(sp => sp.GetRequiredService<SearchManager>());
            services.AddScoped<IListingSearchSource, ListingsSearchSource>();
            services.AddSingleton<ISearchMetrics, PrometheusSearchMetrics>();

            // Reviews module (InMemory SQL Server stand-in)
            services.AddDbContext<ReviewsDbContext>(options => options.UseInMemoryDatabase($"Reviews_{_inMemoryPrefix}"));
            services.AddScoped<ReviewsManager>();
            services.AddScoped<IReviewsApi>(sp => sp.GetRequiredService<ReviewsManager>());
            services.AddScoped<ReviewsLifecycleJobs>();
            services.AddScoped<IListingRatingsProvider, ReviewsListingRatingsProvider>();

            // Messaging module (InMemory SQL Server stand-in + SignalR)
            services.AddDbContext<MessagingDbContext>(options => options.UseInMemoryDatabase($"Messaging_{_inMemoryPrefix}"));
            services.AddSingleton<IMessagingRateLimiter, MessagingRateLimiter>();
            services.AddScoped<MessagingManager>();
            services.AddScoped<IMessagingApi>(sp => sp.GetRequiredService<MessagingManager>());
            services.AddScoped<IHostResponseStatsProvider, MessagingHostResponseStatsProvider>();
            services.AddScoped<IConversationThreadResolver, MessagingThreadResolver>();
            services.AddSingleton<ISignalRMetrics, PrometheusSignalRMetrics>();

            // Analytics module (InMemory SQL Server stand-in)
            services.AddDbContext<AnalyticsDbContext>(options => options.UseInMemoryDatabase($"Analytics_{_inMemoryPrefix}"));
            services.AddSingleton<IAnalyticsCache, MemoryAnalyticsCache>();
            services.AddScoped<AnalyticsManager>();
            services.AddScoped<IAnalyticsApi>(sp => sp.GetRequiredService<AnalyticsManager>());

            services.AddDbContext<BookingDbContext>(options =>
                options.UseNpgsql(
                    _postgres.ConnectionString,
                    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BookingDbContext.SchemaName)));
            services.Configure<BookingFeeOptions>(opts =>
            {
                opts.GuestServiceFeePercent = 12m;
                opts.HostServiceFeePercent = 3m;
            });
            services.AddSingleton<IPricingStrategy, EarlyBirdDiscountStrategy>();
            services.AddSingleton<IPricingStrategy, LastMinuteDiscountStrategy>();
            services.AddSingleton<IPricingStrategy, OccupancySurgeStrategy>();
            services.AddSingleton<PricingCalculator>();
            services.AddScoped<IBookingCalendarRepository, BookingCalendarRepository>();
            services.AddScoped<IBookingRepository, BookingRepository>();
            services.AddScoped<CalendarAndPricingManager>();
            services.AddScoped<BookingManager>();
            services.AddScoped<BookingLifecycleJobs>();
            services.AddScoped<IBookingApi, BookingFacade>();
            services.AddScoped<IBookingPaymentSeam>(sp => sp.GetRequiredService<BookingManager>());
            services.AddScoped<IListingBookingInfoProvider, BookingInfoProvider>();
            services.AddScoped<BookingCrossModuleSeams>();
            services.AddScoped<IBookingAvailabilitySeam>(sp => sp.GetRequiredService<BookingCrossModuleSeams>());
            services.AddScoped<IBookingReviewSeam>(sp => sp.GetRequiredService<BookingCrossModuleSeams>());
            services.AddScoped<IMessagingBookingSeam>(sp => sp.GetRequiredService<BookingCrossModuleSeams>());
            services.AddScoped<IHostUpcomingCheckInsProvider>(sp => sp.GetRequiredService<BookingCrossModuleSeams>());
            services.AddSingleton<IBookingMetrics, PrometheusBookingMetrics>();

            // Notifications module
            services.AddDbContext<NotificationDbContext>(options => options.UseInMemoryDatabase($"Notifications_{_inMemoryPrefix}"));
            services.AddSingleton<IEmailSender, InMemoryEmailSender>();
            services.AddSingleton<INotificationQueue, InMemoryNotificationQueue>();
            services.AddSingleton<INotificationDeliveryLog, InMemoryNotificationDeliveryLog>();
            services.AddScoped<IUserEmailProvider, UsersEmailProviderAdapter>();
            services.AddScoped<IRealtimeNotificationPusher, SignalRNotificationPusherAdapter>();
            services.AddScoped<INotificationRepository, NotificationRepository>();
            services.AddScoped<NotificationsManager>();
            services.AddScoped<INotificationsApi>(sp => sp.GetRequiredService<NotificationsManager>());

            // Payments module (InMemory SQL Server stand-in for Testing)
            services.AddDbContext<PaymentsDbContext>(options => options.UseInMemoryDatabase($"Payments_{_inMemoryPrefix}"));
            services.Configure<PaymentsOptions>(opts => opts.WebhookSecret = string.Empty);
            services.AddSingleton<IPaymentGateway, StubPaymentGateway>();
            services.AddSingleton<IWebhookSignatureVerifier, StubWebhookSignatureVerifier>();
            services.AddSingleton<IRefundProcessor, StubRefundProcessor>();
            services.AddScoped<IWebhookEventStore, DbWebhookEventStore>();
            services.AddScoped<IPaymentsRepository, PaymentsRepository>();
            services.AddScoped<PaymentsManager>();
            services.AddScoped<IPaymentsApi>(sp => sp.GetRequiredService<PaymentsManager>());
            services.AddScoped<PaymentsLifecycleJobs>();
            services.AddScoped<IHostPayoutMethodReader, UsersHostPayoutMethodReader>();
            services.AddSingleton<IEscrowMetrics, PrometheusEscrowMetrics>();

            // MediatR handlers across all modules + OTP capture
            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(typeof(AuthDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(UsersDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(MediaDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(NotificationDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(ListingsDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(BookingDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(PaymentsDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(SearchDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(ReviewsDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(MessagingDbContext).Assembly);
                cfg.RegisterServicesFromAssembly(typeof(AnalyticsDbContext).Assembly);
            });
            services.AddSingleton(Otps);
            services.AddScoped<INotificationHandler<OtpRequested>, OtpCaptureHandler>();

            // Hybrid authentication: Bearer JWT when Authorization header is present, else TestAuth headers
            services.AddAuthentication(options =>
                {
                    options.DefaultScheme = "TestOrJwt";
                    options.DefaultAuthenticateScheme = "TestOrJwt";
                    options.DefaultChallengeScheme = "TestOrJwt";
                })
                .AddPolicyScheme("TestOrJwt", "Test or JWT", options =>
                {
                    options.ForwardDefaultSelector = context =>
                        context.Request.Headers.ContainsKey("Authorization")
                            ? JwtBearerDefaults.AuthenticationScheme
                            : TestAuthHandler.SchemeName;
                })
                .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, bearerOptions =>
                {
                    bearerOptions.MapInboundClaims = false;
                    bearerOptions.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = "StayFlow",
                        ValidateAudience = true,
                        ValidAudience = "StayFlow",
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtSecret)),
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromSeconds(30)
                    };
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    TestAuthHandler.SchemeName,
                    _ => { });

            services.AddControllers()
                .AddApplicationPart(typeof(TestIdempotentController).Assembly);
        });
    }
}

public sealed record CapturedOtp(string Email, string Code);

public sealed class OtpCapture
{
    private readonly List<CapturedOtp> _codes = [];

    public void Add(string email, string code) => _codes.Add(new CapturedOtp(email, code));

    public string LatestFor(string email) =>
        _codes.LastOrDefault(c => string.Equals(c.Email, email, StringComparison.OrdinalIgnoreCase))?.Code
        ?? throw new InvalidOperationException($"No OTP captured for {email}.");
}

public sealed class OtpCaptureHandler(OtpCapture capture) : INotificationHandler<OtpRequested>
{
    public Task Handle(OtpRequested notification, CancellationToken cancellationToken)
    {
        capture.Add(notification.Email, notification.OtpCode);
        return Task.CompletedTask;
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
