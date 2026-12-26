using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Modules.Listings.Data;

public sealed class ListingsDbContextFactory : IDesignTimeDbContextFactory<ListingsDbContext>
{
    public ListingsDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ListingsDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("STAYFLOW_POSTGRES_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql =>
            {
                npgsql.UseNetTopologySuite();
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ListingsDbContext.SchemaName);
            });

        return new ListingsDbContext(optionsBuilder.Options);
    }
}
