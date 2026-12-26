using Npgsql;
using StayFlow.IntegrationTests.Fixtures;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class PostgresFixtureTests
{
    private readonly PostgresContainerFixture _postgres;

    public PostgresFixtureTests(PostgresContainerFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Postgis_and_btree_gist_extensions_are_enabled()
    {
        await using var conn = new NpgsqlConnection(_postgres.ConnectionString);
        await conn.OpenAsync();

        await using var postgisCmd = new NpgsqlCommand("SELECT PostGIS_Version();", conn);
        var version = await postgisCmd.ExecuteScalarAsync() as string;
        Assert.False(string.IsNullOrWhiteSpace(version));

        await using var extCmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_extension WHERE extname IN ('postgis', 'btree_gist');",
            conn);
        var count = Convert.ToInt32(await extCmd.ExecuteScalarAsync());
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task InfraDbContext_tables_exist_after_migration()
    {
        await using var conn = new NpgsqlConnection(_postgres.ConnectionString);
        await conn.OpenAsync();

        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM information_schema.tables
            WHERE table_schema = 'infra'
              AND table_name IN ('outbox_messages', 'idempotency_records');
            """,
            conn);

        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        Assert.Equal(2, count);
    }
}
