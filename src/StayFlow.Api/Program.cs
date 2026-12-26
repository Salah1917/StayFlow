using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FluentValidation;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.SqlServer;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Prometheus;
using Serilog;
using Serilog.Events;
using StackExchange.Redis;
using StayFlow.Api.Infrastructure.Auth;
using StayFlow.Api.Infrastructure.Exceptions;
using StayFlow.Api.Infrastructure.Hangfire;
using StayFlow.Api.Infrastructure.Health;
using StayFlow.Api.Infrastructure.Idempotency;
using StayFlow.Api.Infrastructure.Listings;
using StayFlow.Api.Infrastructure.Notifications;
using StayFlow.Api.Infrastructure.Observability;
using StayFlow.Api.Infrastructure.Outbox;
using StayFlow.Api.Infrastructure.Persistence;
using StayFlow.Api.Infrastructure.RateLimiting;
using StayFlow.Modules.Analytics;
using StayFlow.Modules.Analytics.Services;
using StayFlow.Modules.Auth;
using StayFlow.Modules.Auth.Services;
using StayFlow.Modules.Booking;
using StayFlow.Modules.Booking.Services;
using StayFlow.Modules.Listings;
using StayFlow.Modules.Listings.Services;
using StayFlow.Modules.Media;
using StayFlow.Modules.Media.Services;
using StayFlow.Modules.Messaging;
using StayFlow.Modules.Messaging.Hubs;
using StayFlow.Modules.Messaging.Services;
using StayFlow.Modules.Notifications;
using StayFlow.Modules.Notifications.Services;
using StayFlow.Modules.Payments;
using StayFlow.Modules.Payments.Services;
using StayFlow.Modules.Reviews;
using StayFlow.Modules.Reviews.Services;
using StayFlow.Modules.Search;
using StayFlow.Modules.Search.Services;
using StayFlow.Modules.Users;
using StayFlow.Modules.Users.Services;
using StayFlow.SharedKernel.Behaviors;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Idempotency;
using StayFlow.SharedKernel.Identity;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Middleware;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Time;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseDefaultServiceProvider(options => options.ValidateScopes = false);

builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
        .MinimumLevel.Override("System", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.Console(
            outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {SourceContext} {Message:lj}{NewLine}{Exception}");
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
        context.ProblemDetails.Extensions["trace_id"] = traceId;

        var correlationContext = context.HttpContext.RequestServices.GetService<ICorrelationContext>();
        if (!string.IsNullOrWhiteSpace(correlationContext?.CorrelationId))
        {
            context.ProblemDetails.Extensions["correlation_id"] = correlationContext.CorrelationId;
        }
    };
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<ICorrelationContext, CorrelationContext>();
builder.Services.AddSingleton<ICorrelationIdFactory, CorrelationIdFactory>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// Outbox services
builder.Services.Configure<OutboxOptions>(builder.Configuration.GetSection(OutboxOptions.SectionName));
builder.Services.AddSingleton<IOutboxEventSerializer, SystemTextOutboxEventSerializer>();
builder.Services.AddScoped<IOutboxStore, EfCoreOutboxStore>();
builder.Services.AddScoped<IOutboxJobScheduler, HangfireOutboxJobScheduler>();
builder.Services.AddScoped<OutboxProcessor>();

// Idempotency store
builder.Services.AddScoped<IIdempotencyStore, EfCoreIdempotencyStore>();

// MediatR & FluentValidation
builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    cfg.AddOpenBehavior(typeof(TracingMediatRBehavior<,>));
    cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
});
builder.Services.AddValidatorsFromAssembly(typeof(Program).Assembly);

// Global snake_case JSON & 422 ProblemDetails for invalid request payloads
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
});

builder.Services.AddControllers()
    .AddApplicationPart(typeof(AuthManager).Assembly)
    .AddApplicationPart(typeof(UsersManager).Assembly)
    .AddApplicationPart(typeof(MediaManager).Assembly)
    .AddApplicationPart(typeof(NotificationsManager).Assembly)
    .AddApplicationPart(typeof(ListingsManager).Assembly)
    .AddApplicationPart(typeof(CalendarAndPricingManager).Assembly)
    .AddApplicationPart(typeof(PaymentsManager).Assembly)
    .AddApplicationPart(typeof(SearchManager).Assembly)
    .AddApplicationPart(typeof(ReviewsManager).Assembly)
    .AddApplicationPart(typeof(MessagingManager).Assembly)
    .AddApplicationPart(typeof(AnalyticsManager).Assembly)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = actionContext =>
        {
            var errors = actionContext.ModelState
                .Where(kvp => kvp.Value?.Errors.Count > 0)
                .ToDictionary(
                    kvp => JsonNamingPolicy.SnakeCaseLower.ConvertName(kvp.Key),
                    kvp => kvp.Value!.Errors
                        .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid value." : e.ErrorMessage)
                        .ToArray());

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = ReasonPhrases.GetReasonPhrase(StatusCodes.Status422UnprocessableEntity),
                Detail = "One or more validation errors occurred.",
                Instance = actionContext.HttpContext.Request.Path
            };
            problem.Extensions["code"] = "validation_failed";
            problem.Extensions["errors"] = errors;
            problem.Extensions["trace_id"] = Activity.Current?.Id ?? actionContext.HttpContext.TraceIdentifier;

            return new UnprocessableEntityObjectResult(problem);
        };
    });

var sqlServerConnection = builder.Configuration.GetConnectionString("SqlServer");
var postgresConnection = builder.Configuration.GetConnectionString("Postgres");
var redisConnection = builder.Configuration.GetConnectionString("Redis");
builder.Services.Configure<MinioOptions>(builder.Configuration.GetSection(MinioOptions.SectionName));
var minioEndpoint = builder.Configuration.GetSection(MinioOptions.SectionName).GetValue<string>(nameof(MinioOptions.Endpoint));

var healthChecks = builder.Services
    .AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);

var hasRedis = false;

if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddAuthModule(builder.Configuration);
    builder.Services.AddUsersModule(builder.Configuration);
    builder.Services.AddMediaModule(builder.Configuration);
    builder.Services.AddNotificationsModule(builder.Configuration);
    builder.Services.AddListingsModule(builder.Configuration);
    builder.Services.AddBookingModule(builder.Configuration);
    builder.Services.AddPaymentsModule(builder.Configuration);
    builder.Services.AddSearchModule(builder.Configuration);
    builder.Services.AddReviewsModule(builder.Configuration);
    builder.Services.AddMessagingModule(builder.Configuration);
    builder.Services.AddAnalyticsModule(builder.Configuration);
    builder.Services.AddScoped<IUserEmailProvider, UsersEmailProviderAdapter>();
    builder.Services.AddScoped<IListingPhotosProvider, MediaListingPhotosProvider>();
    builder.Services.AddScoped<IHostSummaryProvider, UsersHostSummaryProvider>();
    builder.Services.AddScoped<IRealtimeNotificationPusher, SignalRNotificationPusherAdapter>();
    builder.Services.AddSingleton<IBookingMetrics, PrometheusBookingMetrics>();
    builder.Services.AddSingleton<IEscrowMetrics, PrometheusEscrowMetrics>();
    builder.Services.AddSingleton<ISearchMetrics, PrometheusSearchMetrics>();
    builder.Services.AddSingleton<ISignalRMetrics, PrometheusSignalRMetrics>();

    if (!string.IsNullOrWhiteSpace(postgresConnection))
    {
        builder.Services.AddDbContext<InfraDbContext>(options =>
            options.UseNpgsql(
                postgresConnection,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InfraDbContext.SchemaName)));

        healthChecks
            .AddNpgSql(postgresConnection, name: "postgres", tags: ["ready"])
            .AddCheck("postgis", new PostGisHealthCheck(postgresConnection), tags: ["ready"]);
    }

    if (!string.IsNullOrWhiteSpace(sqlServerConnection))
    {
        healthChecks.AddSqlServer(sqlServerConnection, name: "sqlserver", tags: ["ready"]);
    }

    if (!string.IsNullOrWhiteSpace(redisConnection))
    {
        hasRedis = true;
        builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var configOptions = ConfigurationOptions.Parse(redisConnection);
            configOptions.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(configOptions);
        });
        builder.Services.AddSingleton<IIdempotencyLock, RedisIdempotencyLock>();
        healthChecks.AddRedis(redisConnection, name: "redis", tags: ["ready"]);
    }
    else
    {
        builder.Services.AddSingleton<IIdempotencyLock, InMemoryIdempotencyLock>();
    }

    if (!string.IsNullOrWhiteSpace(minioEndpoint))
    {
        healthChecks.AddCheck<MinioHealthCheck>("minio", tags: ["ready"]);
    }

    builder.Services.AddStayFlowRateLimiting();
    builder.Services.AddMetrics();
    builder.Services.AddStayFlowOpenTelemetry(builder.Configuration, hasRedis);

    var hangfireEnabled = builder.Configuration.GetValue("Hangfire:Enabled", true);
    if (hangfireEnabled)
    {
        var useInMemoryStorage = builder.Configuration.GetValue("Hangfire:UseInMemoryStorage", false);
        var hangfireStorage = builder.Configuration.GetValue<string>("Hangfire:Storage") ?? "Postgres";
        builder.Services.AddHangfire(cfg =>
        {
            cfg.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings();

            if (useInMemoryStorage)
            {
                cfg.UseInMemoryStorage();
            }
            else if (string.Equals(hangfireStorage, "SqlServer", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(sqlServerConnection))
            {
                cfg.UseSqlServerStorage(sqlServerConnection, new SqlServerStorageOptions
                {
                    SchemaName = "hangfire"
                });
            }
            else if (!string.IsNullOrWhiteSpace(postgresConnection))
            {
                cfg.UsePostgreSqlStorage(opts => opts.UseNpgsqlConnection(postgresConnection));
            }
            else
            {
                cfg.UseInMemoryStorage();
            }
        });

        var workerCount = builder.Configuration.GetValue("Hangfire:WorkerCount", 2);
        builder.Services.AddHangfireServer(options =>
        {
            options.WorkerCount = Math.Max(1, workerCount);
        });
    }

    var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
    if (string.IsNullOrWhiteSpace(jwt.Secret))
    {
        throw new InvalidOperationException("Jwt:Secret must be configured.");
    }

    builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer();

    builder.Services
        .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IOptions<JwtOptions>>((bearerOptions, jwtOptions) =>
        {
            bearerOptions.MapInboundClaims = false;
            bearerOptions.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Value.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtOptions.Value.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Value.Secret)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            bearerOptions.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }
                    return Task.CompletedTask;
                }
            };
        });
}
else
{
    builder.Services.AddSingleton<IIdempotencyLock, InMemoryIdempotencyLock>();
    builder.Services.AddHangfire(cfg => cfg.UseInMemoryStorage());
    builder.Services.AddSignalR();
}

builder.Services.AddStayFlowAuthorization();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo { Title = "StayFlow API", Version = "v1" });

        var xmlPath = Path.Combine(AppContext.BaseDirectory, "StayFlow.Api.xml");
        if (File.Exists(xmlPath))
        {
            c.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
        }

        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT"
        });

        c.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                },
                Array.Empty<string>()
            }
        });
    });
}

var app = builder.Build();

app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms (user={UserId})";
    options.GetLevel = (httpContext, elapsed, ex) =>
    {
        if (ex is not null || httpContext.Response.StatusCode >= 500)
        {
            return LogEventLevel.Error;
        }
        if (httpContext.Request.Path.StartsWithSegments("/health") || httpContext.Request.Path.StartsWithSegments("/ready"))
        {
            return LogEventLevel.Verbose;
        }
        return LogEventLevel.Information;
    };
    options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
    {
        var userId = httpContext.User.FindFirst("user_id")?.Value
            ?? httpContext.User.FindFirst("sub")?.Value
            ?? "anonymous";
        diagnosticContext.Set("UserId", userId);
        diagnosticContext.Set("CorrelationId", httpContext.Response.Headers["X-Request-Id"].FirstOrDefault() ?? "none");
    };
});
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<IdempotencyMiddleware>();

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseRateLimiter();
    app.UseHttpMetrics();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "StayFlow API V1");
        c.RoutePrefix = "swagger";
    });
}

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat");

if (!app.Environment.IsEnvironment("Testing") && app.Configuration.GetValue("Hangfire:Enabled", true))
{
    app.MapHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new HangfireDashboardAuthorizationFilter()]
    });

    try
    {
        using var scope = app.Services.CreateScope();
        var recurringJobs = scope.ServiceProvider.GetService<IRecurringJobManager>();
        recurringJobs?.AddOrUpdate<OutboxProcessor>(
            "outbox-dispatch-pending",
            processor => processor.ProcessPendingBatchAsync(CancellationToken.None),
            "*/1 * * * *");
        recurringJobs?.AddOrUpdate<BookingLifecycleJobs>(
            "booking-expire-holds",
            jobs => jobs.ExpireHoldsAsync(CancellationToken.None),
            "*/1 * * * *");
        recurringJobs?.AddOrUpdate<BookingLifecycleJobs>(
            "booking-checkin-transitions",
            jobs => jobs.ProcessCheckInsAsync(CancellationToken.None),
            "*/15 * * * *");
        recurringJobs?.AddOrUpdate<BookingLifecycleJobs>(
            "booking-checkout-transitions",
            jobs => jobs.ProcessCheckOutsAsync(CancellationToken.None),
            "*/15 * * * *");
        recurringJobs?.AddOrUpdate<PaymentsLifecycleJobs>(
            "payments-release-due-escrows",
            jobs => jobs.ReleaseDueEscrowsAsync(CancellationToken.None),
            "*/15 * * * *");
        recurringJobs?.AddOrUpdate<PaymentsLifecycleJobs>(
            "payments-weekly-payouts",
            jobs => jobs.RunWeeklyPayoutsAsync(CancellationToken.None),
            "0 3 * * 0");
        recurringJobs?.AddOrUpdate<ReviewsLifecycleJobs>(
            "reviews-publish-expired",
            jobs => jobs.PublishExpiredReviewsAsync(CancellationToken.None),
            "0 2 * * *");
    }
    catch (Exception ex) when (app.Environment.IsDevelopment())
    {
        app.Logger.LogWarning(
            ex,
            "Skipping Hangfire recurring job registration because job storage is unreachable in {Environment}.",
            app.Environment.EnvironmentName);
    }
}

app.MapGet("/", () => Results.Ok(new { service = "StayFlow API", status = "ok" }));
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live")
});
app.MapHealthChecks("/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});

if (!app.Environment.IsEnvironment("Testing"))
{
    app.MapMetrics();
}

app.Run();

public partial class Program;
