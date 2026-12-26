using Microsoft.Extensions.Configuration;

namespace StayFlow.Seeder;

public sealed record SeederOptions(
    bool DemoMode,
    int ListingCount,
    int Seed,
    int BatchSize,
    bool DryRun,
    bool ShowHelp,
    string? PostgresConnectionString,
    string? SqlServerConnectionString)
{
    public const int DefaultListingCount = 100_000;
    public const int DefaultDemoListingCount = 20;
    public const int DefaultDemoHostCount = 5;
    public const int DefaultSeed = 1337;
    public const int DefaultBatchSize = 5_000;
    public const int CalendarEntriesPerListing = 5;

    public int HostCount => DemoMode
        ? DefaultDemoHostCount
        : Math.Max(50, ListingCount / 25);

    public int GuestCount => DemoMode ? 10 : Math.Max(200, HostCount);
}

public static class SeederOptionsParser
{
    public static bool TryParse(string[] args, out SeederOptions options, out string? error)
    {
        var demoMode = false;
        var listingCount = SeederOptions.DefaultListingCount;
        var listingCountExplicit = false;
        var seed = SeederOptions.DefaultSeed;
        var batchSize = SeederOptions.DefaultBatchSize;
        var dryRun = false;
        var showHelp = false;
        string? postgres = null;
        string? sqlServer = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    showHelp = true;
                    break;
                case "--demo":
                    demoMode = true;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--listings":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out listingCount) || listingCount <= 0)
                    {
                        options = null!;
                        error = "--listings requires a positive integer.";
                        return false;
                    }
                    listingCountExplicit = true;
                    break;
                case "--seed":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out seed))
                    {
                        options = null!;
                        error = "--seed requires a valid integer.";
                        return false;
                    }
                    break;
                case "--batch-size":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out batchSize) || batchSize <= 0 || batchSize > 50_000)
                    {
                        options = null!;
                        error = "--batch-size requires an integer between 1 and 50000.";
                        return false;
                    }
                    break;
                case "--postgres":
                    if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[++i]))
                    {
                        options = null!;
                        error = "--postgres requires a connection string.";
                        return false;
                    }
                    postgres = args[i];
                    break;
                case "--sqlserver":
                    if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[++i]))
                    {
                        options = null!;
                        error = "--sqlserver requires a connection string.";
                        return false;
                    }
                    sqlServer = args[i];
                    break;
                default:
                    options = null!;
                    error = $"Unknown argument '{arg}'. Use --help for usage.";
                    return false;
            }
        }

        if (demoMode && !listingCountExplicit)
        {
            listingCount = SeederOptions.DefaultDemoListingCount;
        }

        options = new SeederOptions(
            demoMode,
            listingCount,
            seed,
            batchSize,
            dryRun,
            showHelp,
            postgres,
            sqlServer);
        error = null;
        return true;
    }

    public static (string Postgres, string SqlServer) ResolveConnectionStrings(SeederOptions options)
    {
        var apiAppSettings = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "StayFlow.Api", "appsettings.json"));

        var builder = new ConfigurationBuilder()
            .AddEnvironmentVariables();

        if (File.Exists(apiAppSettings))
        {
            builder.AddJsonFile(apiAppSettings, optional: true);
        }

        var config = builder.Build();

        var postgres = options.PostgresConnectionString
            ?? config.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        var sqlServer = options.SqlServerConnectionString
            ?? config.GetConnectionString("SqlServer")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        return (postgres, sqlServer);
    }
}
