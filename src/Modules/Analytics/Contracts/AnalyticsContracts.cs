using System.Text.Json.Serialization;
using StayFlow.SharedKernel.Messaging;

namespace StayFlow.Modules.Analytics.Contracts;

public sealed record DailyBookingsPoint(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("bookings_count")] int BookingsCount,
    [property: JsonPropertyName("gross_revenue")] long GrossRevenue);

public sealed record MonthlyRevenuePoint(
    [property: JsonPropertyName("month")] string Month,
    [property: JsonPropertyName("revenue")] long Revenue,
    [property: JsonPropertyName("bookings_count")] int BookingsCount);

public sealed record TopCityStat(
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("bookings_count")] int BookingsCount,
    [property: JsonPropertyName("gmv")] long Gmv);

public sealed record HostAnalyticsOverviewResponse(
    [property: JsonPropertyName("revenue")] long Revenue,
    [property: JsonPropertyName("gross_revenue")] long GrossRevenue,
    [property: JsonPropertyName("bookings_count")] int BookingsCount,
    [property: JsonPropertyName("booked_nights")] int BookedNights,
    [property: JsonPropertyName("occupancy_rate")] decimal OccupancyRate,
    [property: JsonPropertyName("average_daily_rate")] long AverageDailyRate,
    [property: JsonPropertyName("average_stay_length")] decimal AverageStayLength,
    [property: JsonPropertyName("response_rate")] decimal? ResponseRate,
    [property: JsonPropertyName("upcoming_check_ins")] IReadOnlyList<UpcomingCheckInSummary> UpcomingCheckIns,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("daily_trend")] IReadOnlyList<DailyBookingsPoint> DailyTrend);

public sealed record HostListingAnalyticsResponse(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("revenue")] long Revenue,
    [property: JsonPropertyName("gross_revenue")] long GrossRevenue,
    [property: JsonPropertyName("bookings_count")] int BookingsCount,
    [property: JsonPropertyName("booked_nights")] int BookedNights,
    [property: JsonPropertyName("occupancy_rate")] decimal OccupancyRate,
    [property: JsonPropertyName("average_daily_rate")] long AverageDailyRate,
    [property: JsonPropertyName("average_stay_length")] decimal AverageStayLength,
    [property: JsonPropertyName("cancellation_rate")] decimal CancellationRate,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("revenue_per_month")] IReadOnlyList<MonthlyRevenuePoint> RevenuePerMonth);

public sealed record AdminPlatformAnalyticsResponse(
    [property: JsonPropertyName("gmv")] long Gmv,
    [property: JsonPropertyName("platform_revenue")] long PlatformRevenue,
    [property: JsonPropertyName("active_listings")] int ActiveListings,
    [property: JsonPropertyName("total_bookings")] int TotalBookings,
    [property: JsonPropertyName("cancellation_rate")] decimal CancellationRate,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("bookings_per_day")] IReadOnlyList<DailyBookingsPoint> BookingsPerDay,
    [property: JsonPropertyName("top_cities")] IReadOnlyList<TopCityStat> TopCities);
