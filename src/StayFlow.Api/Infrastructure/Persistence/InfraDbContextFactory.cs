using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Api.Infrastructure.Persistence;

public sealed class InfraDbContextFactory : IDesignTimeDbContextFactory<InfraDbContext>
{
    public InfraDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<InfraDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("STAYFLOW_POSTGRES_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InfraDbContext.SchemaName));

        return new InfraDbContext(optionsBuilder.Options);
    }
}
