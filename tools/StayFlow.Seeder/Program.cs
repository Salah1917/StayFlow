using System.Diagnostics;
using Serilog;
using StayFlow.Seeder;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

if (!SeederOptionsParser.TryParse(args, out var options, out var parseError))
{
    Log.Error("Invalid arguments: {Error}", parseError);
    return 1;
}

if (options.ShowHelp)
{
    Console.WriteLine("""
        StayFlow.Seeder — High-throughput dataset generator for StayFlow

        Usage:
          dotnet run --project tools/StayFlow.Seeder -- [options]

        Options:
          --demo               Seed 5 hosts, 20 realistic listings, photos, bookings, and reviews
          --listings <N>       Number of listings to seed (default: 100000 -> 500000 calendar entries)
          --seed <int>         Deterministic PRNG seed (default: 1337)
          --batch-size <int>   Batch size for binary COPY / SqlBulkCopy (default: 5000)
          --postgres <conn>    Override PostgreSQL connection string
          --sqlserver <conn>   Override SQL Server connection string
          --dry-run            Generate and validate dataset in memory without database writes
          --help, -h           Show this help message
        """);
    return 0;
}

var stopwatch = Stopwatch.StartNew();
var generator = new SeedDatasetGenerator(options);
var (hosts, guests) = generator.GenerateUsers();
var allUsers = hosts.Concat(guests).ToList();

Log.Information(
    "Starting StayFlow seeder (DemoMode={DemoMode}, Listings={ListingCount}, Hosts={HostCount}, Guests={GuestCount}, BatchSize={BatchSize}, DryRun={DryRun})",
    options.DemoMode,
    options.ListingCount,
    hosts.Count,
    guests.Count,
    options.BatchSize,
    options.DryRun);

PostgresBulkWriter? pgWriter = null;
SqlServerBulkWriter? sqlWriter = null;

if (!options.DryRun)
{
    var (postgresConn, sqlServerConn) = SeederOptionsParser.ResolveConnectionStrings(options);
    pgWriter = new PostgresBulkWriter(postgresConn, Log.Logger);
    sqlWriter = new SqlServerBulkWriter(sqlServerConn, Log.Logger);

    await sqlWriter.WriteUsersAsync(allUsers, CancellationToken.None);
}

var totalListings = 0;
var totalCalendar = 0;
var totalBookings = 0;
var totalReviews = 0;
var totalPhotos = 0;
var batchNumber = 0;

foreach (var batch in generator.GenerateListingBatches(hosts, guests))
{
    batchNumber++;
    if (!options.DryRun)
    {
        await pgWriter!.WriteBatchAsync(batch, CancellationToken.None);
        await sqlWriter!.WriteListingSideBatchAsync(batch, CancellationToken.None);
    }

    totalListings += batch.Listings.Count;
    totalCalendar += batch.CalendarEntries.Count;
    totalBookings += batch.Bookings.Count;
    totalReviews += batch.Reviews.Count;
    totalPhotos += batch.Photos.Count;

    Log.Information(
        "Processed batch {BatchNumber}: {ListingsProcessed}/{TotalListings} listings ({CalendarCount} calendar entries so far)",
        batchNumber,
        totalListings,
        options.ListingCount,
        totalCalendar);
}

if (pgWriter is not null)
{
    await pgWriter.DisposeAsync();
}

stopwatch.Stop();
Log.Information(
    "Seeder finished in {ElapsedMs} ms: {Listings} listings, {CalendarEntries} calendar entries, {Bookings} bookings, {Reviews} reviews, {Photos} photos",
    stopwatch.ElapsedMilliseconds,
    totalListings,
    totalCalendar,
    totalBookings,
    totalReviews,
    totalPhotos);

return 0;
