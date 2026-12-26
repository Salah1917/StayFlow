using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.UnitTests.Booking;

public sealed class PricingCalculatorTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Nightly_rate_resolution_follows_priority_override_seasonal_weekend_base()
    {
        // 2026-12-25 is Friday, 2026-12-26 is Saturday, 2026-12-27 is Sunday, 2026-12-24 is Thursday
        var rules = CreateRules(
            basePrice: 8000,
            weekendPrice: 10000,
            seasonalRules: [new SeasonalPriceRule(new DateOnly(2026, 12, 20), new DateOnly(2027, 1, 5), 14000)],
            dateOverrides: [new DatePriceOverride(new DateOnly(2026, 12, 31), 20000)]);

        // Thursday outside season -> base_price
        var dec10 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2026, 12, 10));
        Assert.Equal((8000L, "base_price"), dec10);

        // Friday outside season -> weekend_price
        var dec11 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2026, 12, 11));
        Assert.Equal((10000L, "weekend_price"), dec11);

        // Saturday outside season -> weekend_price
        var dec12 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2026, 12, 12));
        Assert.Equal((10000L, "weekend_price"), dec12);

        // Sunday outside season -> base_price
        var dec13 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2026, 12, 13));
        Assert.Equal((8000L, "base_price"), dec13);

        // Friday inside season -> seasonal_rule wins over weekend_price
        var dec25 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2026, 12, 25));
        Assert.Equal((14000L, "seasonal_rule"), dec25);

        // Dec 31 inside season -> date_override wins over seasonal_rule
        var dec31 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2026, 12, 31));
        Assert.Equal((20000L, "date_override"), dec31);

        // Jan 5 is exclusive upper bound of seasonal rule [2026-12-20, 2027-01-05) -> base_price
        var jan5 = PricingCalculator.ResolveNightRate(rules, new DateOnly(2027, 1, 5));
        Assert.Equal((8000L, "base_price"), jan5);
    }

    [Theory]
    [InlineData(6, 0, null)]
    [InlineData(7, 10, "weekly")]
    [InlineData(27, 10, "weekly")]
    [InlineData(28, 20, "monthly")]
    [InlineData(35, 20, "monthly")]
    public void Stay_discounts_apply_weekly_for_7_to_27_and_monthly_for_28_plus_without_stacking(
        int nights,
        int expectedPercent,
        string? expectedType)
    {
        var rules = CreateRules(
            basePrice: 10000,
            weekendPrice: null,
            weeklyDiscountPercent: 10,
            monthlyDiscountPercent: 20);

        var calculator = new PricingCalculator();
        var checkIn = new DateOnly(2027, 3, 1);
        var checkOut = checkIn.AddDays(nights);

        var quote = calculator.Calculate(rules, checkIn, checkOut, new DateOnly(2027, 2, 1), guestServiceFeePercent: 12m);

        var expectedSubtotal = nights * 10000L;
        var expectedDiscount = expectedSubtotal * expectedPercent / 100L;
        Assert.Equal(expectedSubtotal, quote.AccommodationSubtotal.Amount);
        Assert.Equal(expectedDiscount, quote.LengthOfStayDiscount.Amount);
        Assert.Equal(expectedType, quote.AppliedStayDiscountType);
        Assert.Equal(expectedSubtotal - expectedDiscount, quote.NetAccommodation.Amount);
    }

    [Fact]
    public void EarlyBird_LastMinute_and_OccupancySurge_strategies_apply_deterministically_at_boundaries()
    {
        var rules = CreateRules(
            basePrice: 10000,
            weekendPrice: null,
            cleaningFee: 2000,
            earlyBirdMinDays: 30,
            earlyBirdDiscountPercent: 10,
            lastMinuteMaxDays: 3,
            lastMinuteDiscountPercent: 15,
            occupancyThresholdPercent: 80,
            occupancySurgePercent: 20);

        var calculator = new PricingCalculator();
        var checkIn = new DateOnly(2027, 5, 10);
        var checkOut = new DateOnly(2027, 5, 14); // 4 nights = 40,000

        // 29 days ahead: below EarlyBirdMinDays (30) -> no early bird
        var q29 = calculator.Calculate(rules, checkIn, checkOut, checkIn.AddDays(-29), currentOccupancyPercent: 79m);
        Assert.Empty(q29.StrategyAdjustments);
        Assert.Equal(40000L, q29.NetAccommodation.Amount);

        // 30 days ahead + 80% occupancy: EarlyBird (-10% = -4000) AND OccupancySurge (+20% of 40000 = +8000)
        var q30 = calculator.Calculate(rules, checkIn, checkOut, checkIn.AddDays(-30), currentOccupancyPercent: 80m);
        Assert.Equal(2, q30.StrategyAdjustments.Count);
        Assert.Equal("early_bird_discount", q30.StrategyAdjustments[0].Code);
        Assert.Equal(-4000L, q30.StrategyAdjustments[0].Delta.Amount);
        Assert.Equal("occupancy_surge", q30.StrategyAdjustments[1].Code);
        Assert.Equal(8000L, q30.StrategyAdjustments[1].Delta.Amount);
        Assert.Equal(44000L, q30.NetAccommodation.Amount);
        // Service fee = 12% of (44000 + 2000) = 5520
        Assert.Equal(5520L, q30.GuestServiceFee.Amount);
        Assert.Equal(51520L, q30.Total.Amount);

        // 3 days ahead -> LastMinute (-15% = -6000)
        var q3 = calculator.Calculate(rules, checkIn, checkOut, checkIn.AddDays(-3), currentOccupancyPercent: 50m);
        var lastMin = Assert.Single(q3.StrategyAdjustments);
        Assert.Equal("last_minute_discount", lastMin.Code);
        Assert.Equal(-6000L, lastMin.Delta.Amount);
        Assert.Equal(34000L, q3.NetAccommodation.Amount);

        // 4 days ahead -> no last minute
        var q4 = calculator.Calculate(rules, checkIn, checkOut, checkIn.AddDays(-4), currentOccupancyPercent: 50m);
        Assert.Empty(q4.StrategyAdjustments);
    }

    private static ListingPricing CreateRules(
        long basePrice = 8000,
        long? weekendPrice = 10000,
        long cleaningFee = 0,
        int weeklyDiscountPercent = 0,
        int monthlyDiscountPercent = 0,
        IReadOnlyList<SeasonalPriceRule>? seasonalRules = null,
        IReadOnlyList<DatePriceOverride>? dateOverrides = null,
        int? earlyBirdMinDays = null,
        int earlyBirdDiscountPercent = 0,
        int? lastMinuteMaxDays = null,
        int lastMinuteDiscountPercent = 0,
        int? occupancyThresholdPercent = null,
        int occupancySurgePercent = 0) =>
        ListingPricing.CreateOrUpdate(
            null,
            Guid.NewGuid(),
            basePrice,
            weekendPrice,
            "USD",
            cleaningFee,
            weeklyDiscountPercent,
            monthlyDiscountPercent,
            seasonalRules ?? [],
            dateOverrides ?? [],
            earlyBirdMinDays,
            earlyBirdDiscountPercent,
            lastMinuteMaxDays,
            lastMinuteDiscountPercent,
            occupancyThresholdPercent,
            occupancySurgePercent,
            BaseNow);
}
