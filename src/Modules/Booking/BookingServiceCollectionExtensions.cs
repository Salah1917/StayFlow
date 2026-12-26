using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.Modules.Booking.Services;
using StayFlow.SharedKernel.Listings;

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

        services.AddSingleton<IPricingStrategy, EarlyBirdDiscountStrategy>();
        services.AddSingleton<IPricingStrategy, LastMinuteDiscountStrategy>();
        services.AddSingleton<IPricingStrategy, OccupancySurgeStrategy>();
        services.AddSingleton<PricingCalculator>();

        services.AddScoped<IBookingCalendarRepository, BookingCalendarRepository>();
        services.AddScoped<CalendarAndPricingManager>();
        services.AddScoped<IBookingApi>(provider => provider.GetRequiredService<CalendarAndPricingManager>());
        services.AddScoped<IListingBookingInfoProvider, BookingInfoProvider>();

        services.TryAddScoped<IListingLookupProvider, DefaultListingLookupStub>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(BookingDbContext).Assembly));

        return services;
    }
}
