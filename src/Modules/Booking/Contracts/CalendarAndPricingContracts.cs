using System.Text.Json.Serialization;

namespace StayFlow.Modules.Booking.Contracts;

public sealed record CalendarDayResponse(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("price")] long? Price,
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("booking_id")] Guid? BookingId,
    [property: JsonPropertyName("block_id")] Guid? BlockId);

public sealed record PublicAvailabilityDayResponse(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("status")] string Status);

public sealed record CreateHostBlockRequest(
    [property: JsonPropertyName("from")] DateOnly From,
    [property: JsonPropertyName("to")] DateOnly To,
    [property: JsonPropertyName("reason")] string? Reason);

public sealed record HostBlockResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("from")] DateOnly From,
    [property: JsonPropertyName("to")] DateOnly To,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record SeasonalRuleDto(
    [property: JsonPropertyName("from")] DateOnly From,
    [property: JsonPropertyName("to")] DateOnly To,
    [property: JsonPropertyName("price")] long Price);

public sealed record DateOverrideDto(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("price")] long Price);

public sealed record DynamicPricingStrategiesDto(
    [property: JsonPropertyName("early_bird_min_days")] int? EarlyBirdMinDays,
    [property: JsonPropertyName("early_bird_discount_percent")] int EarlyBirdDiscountPercent,
    [property: JsonPropertyName("last_minute_max_days")] int? LastMinuteMaxDays,
    [property: JsonPropertyName("last_minute_discount_percent")] int LastMinuteDiscountPercent,
    [property: JsonPropertyName("occupancy_threshold_percent")] int? OccupancyThresholdPercent,
    [property: JsonPropertyName("occupancy_surge_percent")] int OccupancySurgePercent);

public sealed record UpsertListingPricingRequest(
    [property: JsonPropertyName("base_price")] long BasePrice,
    [property: JsonPropertyName("weekend_price")] long? WeekendPrice,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("cleaning_fee")] long CleaningFee,
    [property: JsonPropertyName("weekly_discount_percent")] int WeeklyDiscountPercent,
    [property: JsonPropertyName("monthly_discount_percent")] int MonthlyDiscountPercent,
    [property: JsonPropertyName("seasonal_rules")] IReadOnlyList<SeasonalRuleDto>? SeasonalRules,
    [property: JsonPropertyName("date_overrides")] IReadOnlyList<DateOverrideDto>? DateOverrides,
    [property: JsonPropertyName("dynamic_strategies")] DynamicPricingStrategiesDto? DynamicStrategies);

public sealed record ListingPricingResponse(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("base_price")] long BasePrice,
    [property: JsonPropertyName("weekend_price")] long? WeekendPrice,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("cleaning_fee")] long CleaningFee,
    [property: JsonPropertyName("weekly_discount_percent")] int WeeklyDiscountPercent,
    [property: JsonPropertyName("monthly_discount_percent")] int MonthlyDiscountPercent,
    [property: JsonPropertyName("seasonal_rules")] IReadOnlyList<SeasonalRuleDto> SeasonalRules,
    [property: JsonPropertyName("date_overrides")] IReadOnlyList<DateOverrideDto> DateOverrides,
    [property: JsonPropertyName("dynamic_strategies")] DynamicPricingStrategiesDto DynamicStrategies,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt);

public sealed record UpsertBookingSettingsRequest(
    [property: JsonPropertyName("min_nights")] int MinNights,
    [property: JsonPropertyName("max_nights")] int MaxNights,
    [property: JsonPropertyName("advance_notice_days")] int AdvanceNoticeDays,
    [property: JsonPropertyName("booking_window_days")] int BookingWindowDays,
    [property: JsonPropertyName("check_in_time")] string CheckInTime,
    [property: JsonPropertyName("check_out_time")] string CheckOutTime,
    [property: JsonPropertyName("instant_book")] bool InstantBook);

public sealed record BookingSettingsResponse(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("min_nights")] int MinNights,
    [property: JsonPropertyName("max_nights")] int MaxNights,
    [property: JsonPropertyName("advance_notice_days")] int AdvanceNoticeDays,
    [property: JsonPropertyName("booking_window_days")] int BookingWindowDays,
    [property: JsonPropertyName("check_in_time")] string CheckInTime,
    [property: JsonPropertyName("check_out_time")] string CheckOutTime,
    [property: JsonPropertyName("instant_book")] bool InstantBook,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt);
