using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Listings.Authorization;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Services;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Search;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Listings;

public static class ListingsServiceCollectionExtensions
{
    public static IServiceCollection AddListingsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        services.AddDbContext<ListingsDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql =>
                {
                    npgsql.UseNetTopologySuite();
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ListingsDbContext.SchemaName);
                }));

        services.AddMemoryCache();
        services.AddSingleton<AmenitiesCache>();
        services.AddSingleton<PublicListingCache>();
        services.AddSingleton<IAuthorizationHandler, ListingOwnerAuthorizationHandler>();

        services.AddScoped<IListingsRepository, ListingsRepository>();
        services.AddScoped<ListingsManager>();
        services.AddScoped<IListingsApi>(provider => provider.GetRequiredService<ListingsManager>());

        // Wire Listings cross-module providers (replacing Phase 2 stubs)
        services.AddScoped<IListingLookupProvider, ListingsLookupProvider>();
        services.AddScoped<IListingMediaGuard, ListingsMediaGuard>();
        services.AddScoped<IHostListingsProvider, ListingsHostListingsProvider>();
        services.AddScoped<IListingSearchSource, ListingsSearchSource>();

        // Default fallbacks for seams owned by Media / Users / Booking / Reviews
        services.TryAddScoped<IListingPhotosProvider, NullListingPhotosProvider>();
        services.TryAddScoped<IHostSummaryProvider, NullHostSummaryProvider>();
        services.TryAddScoped<IListingBookingInfoProvider, NullListingBookingInfoProvider>();
        services.TryAddScoped<IListingRatingsProvider, NullListingRatingsProvider>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(ListingsDbContext).Assembly));

        return services;
    }
}
