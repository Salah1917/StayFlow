using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.UnitTests.Booking;

public sealed class CancellationPolicyCalculatorTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Flexible_policy_boundary_at_exact_24_hours_before_checkin()
    {
        // Check-in: 2027-01-10 15:00 UTC (3 nights @ 10,000 + 2,500 cleaning = 32,500; 12% service fee = 3,900; total = 36,400)
        var booking = CreateConfirmedBooking("flexible", "UTC", new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13));
        var checkInUtc = new DateTimeOffset(2027, 1, 10, 15, 0, 0, TimeSpan.Zero);

        // Exactly 1 day before -> 100% including service fee
        var atExact24h = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-1));
        Assert.Equal(booking.TotalAmount, atExact24h.RefundAmount);
        Assert.True(atExact24h.GuestServiceFeeRefunded);
        Assert.Equal(100, atExact24h.RefundPercentage);

        // 23h 59m before -> first night (10,000) non-refundable; remaining 2 nights (20,000) + cleaning (2,500) = 22,500; no service fee refund
        var under24h = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddHours(-23).AddMinutes(-59));
        Assert.Equal(22500L, under24h.RefundAmount);
        Assert.False(under24h.GuestServiceFeeRefunded);
    }

    [Fact]
    public void Moderate_policy_boundary_at_exact_5_days_and_4d_23h()
    {
        var booking = CreateConfirmedBooking("moderate", "UTC", new DateOnly(2027, 2, 10), new DateOnly(2027, 2, 13));
        var checkInUtc = new DateTimeOffset(2027, 2, 10, 15, 0, 0, TimeSpan.Zero);

        // Exactly 5 days before -> 100% (36,400)
        var at5d = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-5));
        Assert.Equal(booking.TotalAmount, at5d.RefundAmount);
        Assert.True(at5d.GuestServiceFeeRefunded);

        // 4 days 23 hours before -> 50% of (30,000 + 2,500) = 16,250; no service fee refund
        var at4d23h = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-4).AddHours(-23));
        Assert.Equal(16250L, at4d23h.RefundAmount);
        Assert.False(at4d23h.GuestServiceFeeRefunded);
        Assert.Equal(50, at4d23h.RefundPercentage);
    }

    [Fact]
    public void Strict_policy_boundaries_at_14d_7d_and_under_7d()
    {
        var booking = CreateConfirmedBooking("strict", "UTC", new DateOnly(2027, 3, 20), new DateOnly(2027, 3, 23));
        var checkInUtc = new DateTimeOffset(2027, 3, 20, 15, 0, 0, TimeSpan.Zero);

        // Exactly 14 days -> 100%
        var at14d = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-14));
        Assert.Equal(booking.TotalAmount, at14d.RefundAmount);
        Assert.True(at14d.GuestServiceFeeRefunded);

        // 13d 23h -> 50%
        var under14d = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-13).AddHours(-23));
        Assert.Equal(16250L, under14d.RefundAmount);
        Assert.False(under14d.GuestServiceFeeRefunded);

        // Exactly 7 days -> 50%
        var at7d = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-7));
        Assert.Equal(16250L, at7d.RefundAmount);

        // 6d 23h -> 0%
        var under7d = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddDays(-6).AddHours(-23));
        Assert.Equal(0L, under7d.RefundAmount);
        Assert.Equal(0, under7d.RefundPercentage);
    }

    [Fact]
    public void Evaluates_days_before_using_listing_IANA_time_zone()
    {
        // Africa/Cairo is UTC+2 in January -> check-in 2027-01-10 15:00 local = 13:00 UTC
        var booking = CreateConfirmedBooking("moderate", "Africa/Cairo", new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13));

        // 2027-01-05 13:00 UTC is exact 5 days before 13:00 UTC -> 100%
        var exact5d = CancellationPolicyCalculator.Calculate(booking, new DateTimeOffset(2027, 1, 5, 13, 0, 0, TimeSpan.Zero));
        Assert.Equal(100, exact5d.RefundPercentage);

        // 2027-01-05 14:00 UTC (would look >=5d in UTC if naive 15:00, but in Cairo it's 4d 23h) -> 50%
        var under5dInCairo = CancellationPolicyCalculator.Calculate(booking, new DateTimeOffset(2027, 1, 5, 14, 0, 0, TimeSpan.Zero));
        Assert.Equal(50, under5dInCairo.RefundPercentage);
    }

    [Fact]
    public void Host_cancellation_always_issues_100_percent_refund_including_service_fees()
    {
        var booking = CreateConfirmedBooking("strict", "UTC", new DateOnly(2027, 3, 20), new DateOnly(2027, 3, 23));
        var checkInUtc = new DateTimeOffset(2027, 3, 20, 15, 0, 0, TimeSpan.Zero);

        var hostCancel = CancellationPolicyCalculator.Calculate(booking, checkInUtc.AddHours(-1), isHostCancellation: true);
        Assert.Equal(booking.TotalAmount, hostCancel.RefundAmount);
        Assert.True(hostCancel.GuestServiceFeeRefunded);
        Assert.Equal(100, hostCancel.RefundPercentage);
    }

    private static StayFlow.Modules.Booking.Domain.Booking CreateConfirmedBooking(
        string policy,
        string timeZone,
        DateOnly checkIn,
        DateOnly checkOut)
    {
        var nights = Enumerable.Range(0, checkOut.DayNumber - checkIn.DayNumber)
            .Select(i => new NightlyRateItem(checkIn.AddDays(i), 10000L, "base_price"))
            .ToArray();

        var quote = new PricingQuoteResult(
            nights,
            Money.Of(30000, "USD"),
            Money.Zero("USD"),
            null,
            [],
            Money.Of(30000, "USD"),
            Money.Of(2500, "USD"),
            Money.Of(3900, "USD"),
            Money.Of(36400, "USD"));

        var booking = StayFlow.Modules.Booking.Domain.Booking.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            checkIn,
            checkOut,
            2, 0, 0,
            null,
            instantBook: true,
            quote,
            hostServiceFee: 975,
            "[]",
            policy,
            "policy text",
            timeZone,
            new TimeOnly(15, 0),
            new TimeOnly(11, 0),
            CreatedAt);

        booking.ApplyTransition(BookingTrigger.PaymentSucceeded, "payment:1", "Paid", CreatedAt.AddMinutes(5));
        return booking;
    }
}
