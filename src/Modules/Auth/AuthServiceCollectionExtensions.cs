using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StayFlow.Modules.Auth.Data;
using StayFlow.Modules.Auth.Security;
using StayFlow.Modules.Auth.Services;
using StayFlow.SharedKernel.Accounts;

namespace StayFlow.Modules.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddAuthModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<AuthDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "auth")));
        services.Configure<AuthJwtOptions>(configuration.GetSection(AuthJwtOptions.SectionName));
        services.AddSingleton<TokenHasher>();
        services.AddSingleton<AccessTokenService>();
        services.AddScoped<AuthManager>();
        services.AddScoped<IAuthApi>(provider => provider.GetRequiredService<AuthManager>());
        services.AddScoped<IUserAccountManager, AuthAccountManager>();
        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(AuthDbContext).Assembly));

        return services;
    }
}
