using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Search.Data;
using StayFlow.Modules.Search.Services;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Search;

namespace StayFlow.Modules.Search;

public static class SearchServiceCollectionExtensions
{
    public static IServiceCollection AddSearchModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        services.AddDbContext<SearchDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql =>
                {
                    npgsql.UseNetTopologySuite();
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SearchDbContext.SchemaName);
                }));

        services.AddMemoryCache();
        services.AddScoped<IGeocodingService, SeededPlacesGeocodingService>();
        services.AddScoped<SearchManager>();
        services.AddScoped<ISearchApi>(provider => provider.GetRequiredService<SearchManager>());

        services.TryAddScoped<IListingSearchSource, NullListingSearchSource>();
        services.TryAddScoped<IBookingAvailabilitySeam, NullBookingAvailabilitySeam>();
        services.TryAddScoped<IListingRatingsProvider, NullListingRatingsProviderStub>();
        services.TryAddSingleton<ISearchMetrics, NullSearchMetrics>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(SearchDbContext).Assembly));

        return services;
    }
}
