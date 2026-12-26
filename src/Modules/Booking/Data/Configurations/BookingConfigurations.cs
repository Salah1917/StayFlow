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

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Domain.Booking>
{
    public void Configure(EntityTypeBuilder<Domain.Booking> builder)
    {
        builder.ToTable("bookings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
        builder.Property(x => x.GuestId).HasColumnName("guest_id").IsRequired();
        builder.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
        builder.Property(x => x.CheckIn).HasColumnName("check_in").IsRequired();
        builder.Property(x => x.CheckOut).HasColumnName("check_out").IsRequired();
        builder.Property(x => x.Adults).HasColumnName("adults").IsRequired();
        builder.Property(x => x.Children).HasColumnName("children").IsRequired();
        builder.Property(x => x.Infants).HasColumnName("infants").IsRequired();
        builder.Property(x => x.MessageToHost).HasColumnName("message_to_host").HasMaxLength(Domain.Booking.MaxMessageLength);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(
                s => BookingStateMachine.ToSnakeCase(s),
                raw => ParseStatus(raw))
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ConfirmationCode).HasColumnName("confirmation_code").HasMaxLength(16).IsRequired();
        builder.HasIndex(x => x.ConfirmationCode).IsUnique().HasDatabaseName("ux_bookings_confirmation_code");

        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.AccommodationSubtotal).HasColumnName("accommodation_subtotal").IsRequired();
        builder.Property(x => x.NetAccommodation).HasColumnName("net_accommodation").IsRequired();
        builder.Property(x => x.FirstNightPrice).HasColumnName("first_night_price").IsRequired();
        builder.Property(x => x.CleaningFee).HasColumnName("cleaning_fee").IsRequired();
        builder.Property(x => x.GuestServiceFee).HasColumnName("guest_service_fee").IsRequired();
        builder.Property(x => x.HostServiceFee).HasColumnName("host_service_fee").IsRequired();
        builder.Property(x => x.TotalAmount).HasColumnName("total_amount").IsRequired();
        builder.Property(x => x.NightlyBreakdownJson).HasColumnName("nightly_breakdown_json").HasColumnType("jsonb").IsRequired();

        builder.Property(x => x.CancellationPolicy).HasColumnName("cancellation_policy").HasMaxLength(30).IsRequired();
        builder.Property(x => x.CancellationPolicyVersion).HasColumnName("cancellation_policy_version").IsRequired();
        builder.Property(x => x.CancellationPolicyText).HasColumnName("cancellation_policy_text").HasMaxLength(500).IsRequired();
        builder.Property(x => x.ListingTimeZone).HasColumnName("listing_time_zone").HasMaxLength(80).IsRequired();
        builder.Property(x => x.CheckInTime).HasColumnName("check_in_time").IsRequired();
        builder.Property(x => x.CheckOutTime).HasColumnName("check_out_time").IsRequired();

        builder.Property(x => x.HoldExpiresAt).HasColumnName("hold_expires_at");
        builder.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at");
        builder.Property(x => x.CheckedInAt).HasColumnName("checked_in_at");
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");
        builder.Property(x => x.CancelledAt).HasColumnName("cancelled_at");
        builder.Property(x => x.CancelledBy).HasColumnName("cancelled_by").HasMaxLength(20);
        builder.Property(x => x.CancellationReason).HasColumnName("cancellation_reason").HasMaxLength(500);
        builder.Property(x => x.RefundAmount).HasColumnName("refund_amount");
        builder.Property(x => x.HostPenaltyRecorded).HasColumnName("host_penalty_recorded").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.Ignore(x => x.HostPayoutEstimate);
        builder.Ignore(x => x.DiscountAmount);

        builder.HasMany(x => x.StatusHistory)
            .WithOne()
            .HasForeignKey(h => h.BookingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.StatusHistory).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.GuestId, x.Status }).HasDatabaseName("ix_bookings_guest_status");
        builder.HasIndex(x => new { x.HostId, x.Status }).HasDatabaseName("ix_bookings_host_status");
        builder.HasIndex(x => new { x.Status, x.HoldExpiresAt }).HasDatabaseName("ix_bookings_status_hold_expires");
    }

    private static BookingStatus ParseStatus(string raw) => raw switch
    {
        "requested" => BookingStatus.Requested,
        "pending_payment" => BookingStatus.PendingPayment,
        "confirmed" => BookingStatus.Confirmed,
        "in_stay" => BookingStatus.InStay,
        "completed" => BookingStatus.Completed,
        "expired" => BookingStatus.Expired,
        "declined" => BookingStatus.Declined,
        "cancelled_by_guest" => BookingStatus.CancelledByGuest,
        "cancelled_by_host" => BookingStatus.CancelledByHost,
        _ => BookingStatus.PendingPayment
    };
}

internal sealed class BookingStatusHistoryConfiguration : IEntityTypeConfiguration<BookingStatusHistory>
{
    public void Configure(EntityTypeBuilder<BookingStatusHistory> builder)
    {
        builder.ToTable("booking_status_history");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.BookingId).HasColumnName("booking_id").IsRequired();
        builder.Property(x => x.FromStatus).HasColumnName("from_status").HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.ToStatus).HasColumnName("to_status").HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500);
        builder.Property(x => x.Actor).HasColumnName("actor").HasMaxLength(100).IsRequired();
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(x => x.BookingId).HasDatabaseName("ix_booking_status_history_booking_id");
    }
}
