using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Messaging.Data;
using StayFlow.Modules.Messaging.Services;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddMessagingModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<MessagingDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", MessagingDbContext.SchemaName)));

        var signalR = services.AddSignalR();
        var redisConnection = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            signalR.AddStackExchangeRedis(redisConnection, options =>
            {
                options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("stayflow:signalr:");
                options.Configuration.AbortOnConnectFail = false;
            });
        }

        services.AddSingleton<IMessagingRateLimiter, MessagingRateLimiter>();
        services.AddScoped<MessagingManager>();
        services.AddScoped<IMessagingApi>(p => p.GetRequiredService<MessagingManager>());

        // Wire Phase 2 & 4 seams
        services.AddScoped<IHostResponseStatsProvider, MessagingHostResponseStatsProvider>();
        services.AddScoped<IConversationThreadResolver, MessagingThreadResolver>();

        services.TryAddScoped<IMessagingBookingSeam, NullMessagingBookingSeam>();
        services.TryAddScoped<IListingLookupProvider, NullListingLookupForMessaging>();
        services.TryAddSingleton<ISignalRMetrics, NullSignalRMetrics>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(MessagingDbContext).Assembly));

        return services;
    }
}
