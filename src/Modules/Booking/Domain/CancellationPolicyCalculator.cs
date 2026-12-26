using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public sealed record CancellationRefundResult(
    long RefundAmount,
    string Currency,
    bool GuestServiceFeeRefunded,
    int RefundPercentage,
    string PolicyApplied,
    string Explanation);

/// <summary>
/// Pure, deterministic cancellation refund calculator using the booking's
/// stored policy snapshot and listing IANA time zone.
/// </summary>
public static class CancellationPolicyCalculator
{
    public static CancellationRefundResult Calculate(
        Booking booking,
        DateTimeOffset cancelledAtUtc,
        bool isHostCancellation = false)
    {
        if (isHostCancellation)
        {
            return new CancellationRefundResult(
                booking.TotalAmount,
                booking.Currency,
                GuestServiceFeeRefunded: true,
                RefundPercentage: 100,
                booking.CancellationPolicy,
                "Host cancellation issues a 100% refund including service fees.");
        }

        if (booking.Status is BookingStatus.PendingPayment or BookingStatus.Requested)
        {
            return new CancellationRefundResult(
                0L,
                booking.Currency,
                GuestServiceFeeRefunded: false,
                RefundPercentage: 0,
                booking.CancellationPolicy,
                "No payment has been collected yet.");
        }

        var checkInInstantUtc = BookingTimeZoneHelper.ToUtcInstant(
            booking.CheckIn,
            booking.CheckInTime,
            booking.ListingTimeZone);
        var timeUntilCheckIn = checkInInstantUtc - cancelledAtUtc;

        var accommodationAndCleaning = booking.NetAccommodation + booking.CleaningFee;
        var policy = booking.CancellationPolicy.ToLowerInvariant();

        return policy switch
        {
            "flexible" => CalculateFlexible(booking, accommodationAndCleaning, timeUntilCheckIn),
            "moderate" => CalculateModerate(booking, accommodationAndCleaning, timeUntilCheckIn),
            "strict" => CalculateStrict(booking, accommodationAndCleaning, timeUntilCheckIn),
            _ => CalculateModerate(booking, accommodationAndCleaning, timeUntilCheckIn)
        };
    }

    private static CancellationRefundResult CalculateFlexible(
        Booking booking,
        long accommodationAndCleaning,
        TimeSpan timeUntilCheckIn)
    {
        if (timeUntilCheckIn >= TimeSpan.FromDays(1))
        {
            return new CancellationRefundResult(
                booking.TotalAmount,
                booking.Currency,
                GuestServiceFeeRefunded: true,
                RefundPercentage: 100,
                "flexible",
                "100% refund when cancelled at least 1 day before check-in.");
        }

        var nonRefundableFirstNight = Math.Min(booking.FirstNightPrice, booking.NetAccommodation);
        var refund = Math.Max(0L, accommodationAndCleaning - nonRefundableFirstNight);
        var approxPct = accommodationAndCleaning == 0
            ? 0
            : (int)Math.Round(refund * 100m / accommodationAndCleaning, MidpointRounding.AwayFromZero);

        return new CancellationRefundResult(
            refund,
            booking.Currency,
            GuestServiceFeeRefunded: false,
            RefundPercentage: approxPct,
            "flexible",
            "Cancelled within 1 day of check-in: first night is non-refundable; remaining nights and cleaning fee are refunded.");
    }

    private static CancellationRefundResult CalculateModerate(
        Booking booking,
        long accommodationAndCleaning,
        TimeSpan timeUntilCheckIn)
    {
        if (timeUntilCheckIn >= TimeSpan.FromDays(5))
        {
            return new CancellationRefundResult(
                booking.TotalAmount,
                booking.Currency,
                GuestServiceFeeRefunded: true,
                RefundPercentage: 100,
                "moderate",
                "100% refund when cancelled at least 5 days before check-in.");
        }

        var refund = Money.Of(accommodationAndCleaning, booking.Currency).Percentage(50m).Amount;
        return new CancellationRefundResult(
            refund,
            booking.Currency,
            GuestServiceFeeRefunded: false,
            RefundPercentage: 50,
            "moderate",
            "Cancelled less than 5 days before check-in: 50% of accommodation and cleaning fee is refunded.");
    }

    private static CancellationRefundResult CalculateStrict(
        Booking booking,
        long accommodationAndCleaning,
        TimeSpan timeUntilCheckIn)
    {
        if (timeUntilCheckIn >= TimeSpan.FromDays(14))
        {
            return new CancellationRefundResult(
                booking.TotalAmount,
                booking.Currency,
                GuestServiceFeeRefunded: true,
                RefundPercentage: 100,
                "strict",
                "100% refund when cancelled at least 14 days before check-in.");
        }

        if (timeUntilCheckIn >= TimeSpan.FromDays(7))
        {
            var refund = Money.Of(accommodationAndCleaning, booking.Currency).Percentage(50m).Amount;
            return new CancellationRefundResult(
                refund,
                booking.Currency,
                GuestServiceFeeRefunded: false,
                RefundPercentage: 50,
                "strict",
                "Cancelled 7 to 13 days before check-in: 50% of accommodation and cleaning fee is refunded.");
        }

        return new CancellationRefundResult(
            0L,
            booking.Currency,
            GuestServiceFeeRefunded: false,
            RefundPercentage: 0,
            "strict",
            "Cancelled less than 7 days before check-in: non-refundable under strict policy.");
    }
}
