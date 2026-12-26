using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Modules.Search.Data;

public sealed class SearchDbContextFactory : IDesignTimeDbContextFactory<SearchDbContext>
{
    public SearchDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SearchDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("STAYFLOW_POSTGRES_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql =>
            {
                npgsql.UseNetTopologySuite();
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SearchDbContext.SchemaName);
            });

        return new SearchDbContext(optionsBuilder.Options);
    }
}
