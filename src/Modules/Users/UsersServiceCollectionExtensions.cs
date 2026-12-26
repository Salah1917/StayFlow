using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Users.Data;
using StayFlow.Modules.Users.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Payments;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Users;

public static class UsersServiceCollectionExtensions
{
    public static IServiceCollection AddUsersModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<UsersDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "users")));
        services.AddMemoryCache();
        services.AddSingleton<UserMeCache>();
        services.AddSingleton<HostProfileCache>();
        services.AddScoped<IUsersRepository, UsersRepository>();
        services.AddScoped<UsersManager>();
        services.AddScoped<IUsersApi>(provider => provider.GetRequiredService<UsersManager>());
        services.AddScoped<IUserProfileSnapshotProvider, UsersProfileSnapshotProvider>();

        // Default cross-module stubs until Listings, Messaging, and real Payouts wire their adapters.
        services.TryAddScoped<IHostListingsProvider, NullHostListingsProvider>();
        services.TryAddScoped<IHostResponseStatsProvider, NullHostResponseStatsProvider>();
        services.TryAddScoped<IPayoutProvider, FakePayoutProvider>();
        services.AddScoped<IHostPayoutMethodReader, UsersHostPayoutMethodReader>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(UsersDbContext).Assembly));

        return services;
    }
}
