using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.Modules.Booking.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Reviews;
using StayFlow.SharedKernel.Search;

namespace StayFlow.Modules.Booking;

public static class BookingServiceCollectionExtensions
{
    public static IServiceCollection AddBookingModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        services.AddDbContext<BookingDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BookingDbContext.SchemaName)));

        services.Configure<BookingFeeOptions>(configuration.GetSection(BookingFeeOptions.SectionName));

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
        services.AddScoped<IBookingPaymentSeam>(provider => provider.GetRequiredService<BookingManager>());
        services.AddScoped<IListingBookingInfoProvider, BookingInfoProvider>();
        services.AddScoped<BookingCrossModuleSeams>();
        services.AddScoped<IBookingAvailabilitySeam>(p => p.GetRequiredService<BookingCrossModuleSeams>());
        services.AddScoped<IBookingReviewSeam>(p => p.GetRequiredService<BookingCrossModuleSeams>());
        services.AddScoped<IMessagingBookingSeam>(p => p.GetRequiredService<BookingCrossModuleSeams>());
        services.AddScoped<IHostUpcomingCheckInsProvider>(p => p.GetRequiredService<BookingCrossModuleSeams>());

        services.TryAddScoped<IListingLookupProvider, DefaultListingLookupStub>();
        services.TryAddScoped<IUserProfileSnapshotProvider, NullUserProfileSnapshotProvider>();
        services.TryAddScoped<IConversationThreadResolver, NullConversationThreadResolver>();
        services.TryAddScoped<IOutboxStore, NullOutboxStore>();
        services.TryAddScoped<IOutboxJobScheduler, NullOutboxJobScheduler>();
        services.TryAddSingleton<IOutboxEventSerializer, SystemTextOutboxEventSerializer>();
        services.TryAddSingleton<IBookingMetrics, NullBookingMetrics>();
        services.TryAddSingleton<ICorrelationContext, CorrelationContext>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(BookingDbContext).Assembly));

        return services;
    }
}
