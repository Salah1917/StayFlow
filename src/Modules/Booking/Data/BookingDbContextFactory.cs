using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Modules.Booking.Data;

public sealed class BookingDbContextFactory : IDesignTimeDbContextFactory<BookingDbContext>
{
    public BookingDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<BookingDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("STAYFLOW_POSTGRES_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=stayflow;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BookingDbContext.SchemaName));

        return new BookingDbContext(optionsBuilder.Options);
    }
}
