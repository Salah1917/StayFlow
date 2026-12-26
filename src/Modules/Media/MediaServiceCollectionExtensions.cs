using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Minio;
using StayFlow.Modules.Media.Data;
using StayFlow.Modules.Media.Services;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Media;

public static class MediaServiceCollectionExtensions
{
    public static IServiceCollection AddMediaModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<MediaDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "media")));

        services.Configure<MediaMinioOptions>(configuration.GetSection(MediaMinioOptions.SectionName));
        var minioOptions = configuration.GetSection(MediaMinioOptions.SectionName).Get<MediaMinioOptions>();

        if (minioOptions is not null && !string.IsNullOrWhiteSpace(minioOptions.Endpoint))
        {
            var endpoint = minioOptions.Endpoint
                .Replace("http://", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("https://", string.Empty, StringComparison.OrdinalIgnoreCase)
                .TrimEnd('/');

            services.AddMinio(configureClient =>
            {
                configureClient
                    .WithEndpoint(endpoint)
                    .WithCredentials(minioOptions.AccessKey, minioOptions.SecretKey)
                    .WithSSL(minioOptions.UseSsl);
            });
            services.AddSingleton<IObjectStorage, MinioObjectStorage>();
        }
        else
        {
            services.AddSingleton<IObjectStorage, InMemoryObjectStorage>();
        }

        services.AddSingleton<IFileValidator, FileValidator>();
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.TryAddScoped<IListingMediaGuard, PermissiveListingMediaGuard>();

        services.AddScoped<IMediaRepository, MediaRepository>();
        services.AddScoped<MediaManager>();
        services.AddScoped<IMediaApi>(provider => provider.GetRequiredService<MediaManager>());

        return services;
    }
}
