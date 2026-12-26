using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Booking.Domain;

namespace StayFlow.Modules.Booking.Data;

public sealed class BookingDbContext : DbContext
{
    public const string SchemaName = "booking";

    public BookingDbContext(DbContextOptions<BookingDbContext> options) : base(options)
    {
    }

    public DbSet<CalendarEntry> CalendarEntries => Set<CalendarEntry>();
    public DbSet<ListingPricing> ListingPricings => Set<ListingPricing>();
    public DbSet<ListingBookingSettings> ListingBookingSettings => Set<ListingBookingSettings>();
    public DbSet<Domain.Booking> Bookings => Set<Domain.Booking>();
    public DbSet<BookingStatusHistory> BookingStatusHistory => Set<BookingStatusHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.HasPostgresExtension("btree_gist");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
