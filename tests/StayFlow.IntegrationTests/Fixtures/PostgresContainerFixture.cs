using Microsoft.EntityFrameworkCore;
using Npgsql;
using StayFlow.Api.Infrastructure.Persistence;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Search.Data;
using Testcontainers.PostgreSql;

namespace StayFlow.IntegrationTests.Fixtures;

/// <summary>
/// Reusable Testcontainers fixture running PostgreSQL 16 + PostGIS (<c>postgis/postgis:16-3.4</c>)
/// with <c>postgis</c> and <c>btree_gist</c> extensions enabled and <see cref="InfraDbContext"/> migrated.
/// </summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    public const string PostGisImage = "postgis/postgis:16-3.4";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(PostGisImage)
        .WithDatabase("stayflow_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand(
            "CREATE EXTENSION IF NOT EXISTS postgis; CREATE EXTENSION IF NOT EXISTS btree_gist;",
            conn))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        await using var db = CreateInfraDbContext();
        await db.Database.MigrateAsync();

        await using var listingsDb = CreateListingsDbContext();
        await listingsDb.Database.MigrateAsync();

        await using var bookingDb = CreateBookingDbContext();
        await bookingDb.Database.MigrateAsync();

        await using var searchDb = CreateSearchDbContext();
        await searchDb.Database.MigrateAsync();
    }

    public InfraDbContext CreateInfraDbContext()
    {
        var options = new DbContextOptionsBuilder<InfraDbContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InfraDbContext.SchemaName))
            .Options;

        return new InfraDbContext(options);
    }

    public ListingsDbContext CreateListingsDbContext()
    {
        var options = new DbContextOptionsBuilder<ListingsDbContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql =>
                {
                    npgsql.UseNetTopologySuite();
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ListingsDbContext.SchemaName);
                })
            .Options;

        return new ListingsDbContext(options);
    }

    public BookingDbContext CreateBookingDbContext()
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BookingDbContext.SchemaName))
            .Options;

        return new BookingDbContext(options);
    }

    public SearchDbContext CreateSearchDbContext()
    {
        var options = new DbContextOptionsBuilder<SearchDbContext>()
            .UseNpgsql(
                ConnectionString,
                npgsql =>
                {
                    npgsql.UseNetTopologySuite();
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SearchDbContext.SchemaName);
                })
            .Options;

        return new SearchDbContext(options);
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresContainerFixture>
{
    public const string Name = "Postgres";
}
