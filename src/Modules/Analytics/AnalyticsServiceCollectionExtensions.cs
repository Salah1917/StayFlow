using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Analytics.Data;
using StayFlow.Modules.Analytics.Services;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Analytics;

public static class AnalyticsServiceCollectionExtensions
{
    public static IServiceCollection AddAnalyticsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<AnalyticsDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", AnalyticsDbContext.SchemaName)));

        services.AddMemoryCache();
        services.AddSingleton<IAnalyticsCache, MemoryAnalyticsCache>();
        services.AddScoped<AnalyticsManager>();
        services.AddScoped<IAnalyticsApi>(p => p.GetRequiredService<AnalyticsManager>());

        services.TryAddScoped<IListingLookupProvider, NullListingLookupForAnalytics>();
        services.TryAddScoped<IHostResponseStatsProvider, NullHostResponseStatsForAnalytics>();
        services.TryAddScoped<IHostUpcomingCheckInsProvider, NullUpcomingCheckInsForAnalytics>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(AnalyticsDbContext).Assembly));

        return services;
    }
}
