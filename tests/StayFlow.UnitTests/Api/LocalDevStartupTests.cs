using Hangfire;
using Hangfire.InMemory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace StayFlow.UnitTests.Api;

public sealed class LocalDevStartupTests
{
    [Fact]
    public void Appsettings_defaults_keep_hangfire_in_memory_storage_disabled()
    {
        var apiDir = FindApiProjectDirectory();
        var config = new ConfigurationBuilder()
            .SetBasePath(apiDir)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        Assert.False(config.GetValue<bool>("Hangfire:UseInMemoryStorage"));
        Assert.False(string.IsNullOrWhiteSpace(config.GetConnectionString("Redis")));
    }

    [Fact]
    public void Appsettings_development_disables_redis_and_enables_hangfire_in_memory_storage()
    {
        var apiDir = FindApiProjectDirectory();
        var config = new ConfigurationBuilder()
            .SetBasePath(apiDir)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: false)
            .Build();

        Assert.Equal(string.Empty, config.GetConnectionString("Redis"));
        Assert.True(config.GetValue<bool>("Hangfire:UseInMemoryStorage"));
    }

    [Fact]
    public void Hangfire_use_in_memory_storage_registers_in_memory_job_storage()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHangfire(cfg => cfg.UseInMemoryStorage());

        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<JobStorage>();

        Assert.IsType<InMemoryStorage>(storage);
    }

    private static string FindApiProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "StayFlow.Api");
            if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/StayFlow.Api directory.");
    }
}
