using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Reviews.Data;
using StayFlow.Modules.Reviews.Services;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Reviews;

namespace StayFlow.Modules.Reviews;

public static class ReviewsServiceCollectionExtensions
{
    public static IServiceCollection AddReviewsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<ReviewsDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ReviewsDbContext.SchemaName)));

        services.AddScoped<ReviewsManager>();
        services.AddScoped<IReviewsApi>(p => p.GetRequiredService<ReviewsManager>());
        services.AddScoped<ReviewsLifecycleJobs>();

        // Wire Phase 3 real listing ratings provider
        services.AddScoped<IListingRatingsProvider, ReviewsListingRatingsProvider>();
        services.TryAddScoped<IBookingReviewSeam, NullBookingReviewSeam>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(ReviewsDbContext).Assembly));

        return services;
    }
}
