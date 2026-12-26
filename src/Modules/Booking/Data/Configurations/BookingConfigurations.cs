using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using StayFlow.Modules.Booking.Domain;

namespace StayFlow.Modules.Booking.Data.Configurations;

internal sealed class CalendarEntryConfiguration : IEntityTypeConfiguration<CalendarEntry>
{
    public void Configure(EntityTypeBuilder<CalendarEntry> builder)
    {
        builder.ToTable("calendar_entries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
        builder.Property(x => x.StayRange)
            .HasColumnName("stay_range")
            .HasColumnType("daterange")
            .IsRequired();

        builder.Property(x => x.Kind)
            .HasColumnName("kind")
            .HasConversion(
                k => KindToString(k),
                raw => StringToKind(raw))
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.BookingId).HasColumnName("booking_id");
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(CalendarEntry.MaxReasonLength);
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.Ignore(x => x.CheckIn);
        builder.Ignore(x => x.CheckOut);

        builder.HasIndex(x => new { x.ListingId, x.IsActive })
            .HasDatabaseName("ix_calendar_entries_listing_active");
    }

    private static string KindToString(CalendarEntryKind kind) => kind switch
    {
        CalendarEntryKind.GuestBooking => "guest_booking",
        CalendarEntryKind.HostBlock => "host_block",
        _ => "host_block"
    };

    private static CalendarEntryKind StringToKind(string raw) => raw switch
    {
        "guest_booking" => CalendarEntryKind.GuestBooking,
        "host_block" => CalendarEntryKind.HostBlock,
        _ => CalendarEntryKind.HostBlock
    };
}

internal sealed class ListingPricingConfiguration : IEntityTypeConfiguration<ListingPricing>
{
    public void Configure(EntityTypeBuilder<ListingPricing> builder)
    {
        builder.ToTable("listing_pricings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("listing_id").ValueGeneratedNever();
        builder.Ignore(x => x.ListingId);

        builder.Property(x => x.BasePrice).HasColumnName("base_price").IsRequired();
        builder.Property(x => x.WeekendPrice).HasColumnName("weekend_price");
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.CleaningFee).HasColumnName("cleaning_fee").IsRequired();
        builder.Property(x => x.WeeklyDiscountPercent).HasColumnName("weekly_discount_percent").IsRequired();
        builder.Property(x => x.MonthlyDiscountPercent).HasColumnName("monthly_discount_percent").IsRequired();

        var seasonalConverter = new ValueConverter<List<SeasonalPriceRule>, string>(
            v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web),
            v => JsonSerializer.Deserialize<List<SeasonalPriceRule>>(v, JsonSerializerOptions.Web) ?? new List<SeasonalPriceRule>());
        var seasonalComparer = new ValueComparer<List<SeasonalPriceRule>>(
            (l, r) => (l ?? new()).SequenceEqual(r ?? new()),
            v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
            v => v.ToList());

        builder.Property(x => x.SeasonalRules)
            .HasColumnName("seasonal_rules")
            .HasColumnType("jsonb")
            .HasConversion(seasonalConverter, seasonalComparer)
            .IsRequired();

        var overrideConverter = new ValueConverter<List<DatePriceOverride>, string>(
            v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web),
            v => JsonSerializer.Deserialize<List<DatePriceOverride>>(v, JsonSerializerOptions.Web) ?? new List<DatePriceOverride>());
        var overrideComparer = new ValueComparer<List<DatePriceOverride>>(
            (l, r) => (l ?? new()).SequenceEqual(r ?? new()),
            v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
            v => v.ToList());

        builder.Property(x => x.DateOverrides)
            .HasColumnName("date_overrides")
            .HasColumnType("jsonb")
            .HasConversion(overrideConverter, overrideComparer)
            .IsRequired();

        builder.Property(x => x.EarlyBirdMinDays).HasColumnName("early_bird_min_days");
        builder.Property(x => x.EarlyBirdDiscountPercent).HasColumnName("early_bird_discount_percent").IsRequired();
        builder.Property(x => x.LastMinuteMaxDays).HasColumnName("last_minute_max_days");
        builder.Property(x => x.LastMinuteDiscountPercent).HasColumnName("last_minute_discount_percent").IsRequired();
        builder.Property(x => x.OccupancyThresholdPercent).HasColumnName("occupancy_threshold_percent");
        builder.Property(x => x.OccupancySurgePercent).HasColumnName("occupancy_surge_percent").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
    }
}

internal sealed class ListingBookingSettingsConfiguration : IEntityTypeConfiguration<ListingBookingSettings>
{
    public void Configure(EntityTypeBuilder<ListingBookingSettings> builder)
    {
        builder.ToTable("listing_booking_settings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("listing_id").ValueGeneratedNever();
        builder.Ignore(x => x.ListingId);

        builder.Property(x => x.MinNights).HasColumnName("min_nights").IsRequired();
        builder.Property(x => x.MaxNights).HasColumnName("max_nights").IsRequired();
        builder.Property(x => x.AdvanceNoticeDays).HasColumnName("advance_notice_days").IsRequired();
        builder.Property(x => x.BookingWindowDays).HasColumnName("booking_window_days").IsRequired();
        builder.Property(x => x.CheckInTime).HasColumnName("check_in_time").IsRequired();
        builder.Property(x => x.CheckOutTime).HasColumnName("check_out_time").IsRequired();
        builder.Property(x => x.InstantBook).HasColumnName("instant_book").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
    }
}
