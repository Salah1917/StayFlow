using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Analytics.Domain;

namespace StayFlow.Modules.Analytics.Data;

public sealed class AnalyticsDbContext : DbContext
{
    public const string SchemaName = "analytics";

    public AnalyticsDbContext(DbContextOptions<AnalyticsDbContext> options) : base(options)
    {
    }

    public DbSet<DailyBookingMetric> DailyBookings => Set<DailyBookingMetric>();
    public DbSet<ListingAnalyticsMetric> ListingMetrics => Set<ListingAnalyticsMetric>();
    public DbSet<BookingProjectionRecord> BookingProjections => Set<BookingProjectionRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<DailyBookingMetric>(entity =>
        {
            entity.ToTable("daily_bookings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.Date).HasColumnName("date").IsRequired();
            entity.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
            entity.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
            entity.Property(x => x.City).HasColumnName("city").HasMaxLength(120).IsRequired();
            entity.Property(x => x.ConfirmedCount).HasColumnName("confirmed_count").IsRequired();
            entity.Property(x => x.CancelledCount).HasColumnName("cancelled_count").IsRequired();
            entity.Property(x => x.CompletedCount).HasColumnName("completed_count").IsRequired();
            entity.Property(x => x.BookedNights).HasColumnName("booked_nights").IsRequired();
            entity.Property(x => x.GrossRevenue).HasColumnName("gross_revenue").IsRequired();
            entity.Property(x => x.HostPayout).HasColumnName("host_payout").IsRequired();
            entity.Property(x => x.RefundsAmount).HasColumnName("refunds_amount").IsRequired();
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasIndex(x => new { x.Date, x.ListingId }).IsUnique().HasDatabaseName("ux_daily_bookings_date_listing");
            entity.HasIndex(x => new { x.HostId, x.Date }).HasDatabaseName("ix_daily_bookings_host_date");
        });

        modelBuilder.Entity<ListingAnalyticsMetric>(entity =>
        {
            entity.ToTable("listing_metrics");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("listing_id").ValueGeneratedNever();
            entity.Ignore(x => x.ListingId);
            entity.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.City).HasColumnName("city").HasMaxLength(120).IsRequired();
            entity.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
            entity.Property(x => x.ConfirmedBookings).HasColumnName("confirmed_bookings").IsRequired();
            entity.Property(x => x.CancelledBookings).HasColumnName("cancelled_bookings").IsRequired();
            entity.Property(x => x.CompletedBookings).HasColumnName("completed_bookings").IsRequired();
            entity.Property(x => x.BookedNights).HasColumnName("booked_nights").IsRequired();
            entity.Property(x => x.GrossRevenue).HasColumnName("gross_revenue").IsRequired();
            entity.Property(x => x.HostPayout).HasColumnName("host_payout").IsRequired();
            entity.Property(x => x.RefundsAmount).HasColumnName("refunds_amount").IsRequired();
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasIndex(x => x.HostId).HasDatabaseName("ix_listing_metrics_host_id");
            entity.HasIndex(x => x.IsActive).HasDatabaseName("ix_listing_metrics_is_active");
        });

        modelBuilder.Entity<BookingProjectionRecord>(entity =>
        {
            entity.ToTable("booking_projections");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("booking_id").ValueGeneratedNever();
            entity.Ignore(x => x.BookingId);
            entity.Ignore(x => x.Nights);
            entity.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
            entity.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
            entity.Property(x => x.City).HasColumnName("city").HasMaxLength(120).IsRequired();
            entity.Property(x => x.CheckIn).HasColumnName("check_in").IsRequired();
            entity.Property(x => x.CheckOut).HasColumnName("check_out").IsRequired();
            entity.Property(x => x.GrossAmount).HasColumnName("gross_amount").IsRequired();
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(x => x.IsCancelled).HasColumnName("is_cancelled").IsRequired();
            entity.Property(x => x.IsCompleted).HasColumnName("is_completed").IsRequired();
            entity.Property(x => x.EscrowReleasedRecorded).HasColumnName("escrow_released_recorded").IsRequired();
            entity.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at").IsRequired();
        });

        base.OnModelCreating(modelBuilder);
    }
}
