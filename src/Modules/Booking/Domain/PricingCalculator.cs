using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public sealed record NightlyRateItem(
    DateOnly Date,
    long PriceMinorUnits,
    string Source);

public sealed record PricingQuoteResult(
    IReadOnlyList<NightlyRateItem> Nights,
    Money AccommodationSubtotal,
    Money LengthOfStayDiscount,
    string? AppliedStayDiscountType,
    IReadOnlyList<PricingAdjustment> StrategyAdjustments,
    Money NetAccommodation,
    Money CleaningFee,
    Money GuestServiceFee,
    Money Total);

/// <summary>
/// Pure, deterministic pricing calculator with zero database dependencies.
/// Priority per night: date override -> seasonal rule -> weekend (Fri/Sat) -> base price.
/// </summary>
public sealed class PricingCalculator
{
    public const decimal DefaultGuestServiceFeePercent = 12m;

    private readonly IReadOnlyList<IPricingStrategy> _strategies;

    public PricingCalculator()
        : this([
            new EarlyBirdDiscountStrategy(),
            new LastMinuteDiscountStrategy(),
            new OccupancySurgeStrategy()
        ])
    {
    }

    public PricingCalculator(IEnumerable<IPricingStrategy> strategies)
    {
        _strategies = strategies
            .OrderBy(s => s.Order)
            .ThenBy(s => s.Code, StringComparer.Ordinal)
            .ToArray();
    }

    public static (long PriceMinorUnits, string Source) ResolveNightRate(ListingPricing rules, DateOnly nightDate)
    {
        var dateOverride = rules.DateOverrides.FirstOrDefault(o => o.Date == nightDate);
        if (dateOverride is not null)
        {
            return (dateOverride.Price, "date_override");
        }

        var seasonal = rules.SeasonalRules.FirstOrDefault(s => s.From <= nightDate && nightDate < s.To);
        if (seasonal is not null)
        {
            return (seasonal.Price, "seasonal_rule");
        }

        if (rules.WeekendPrice.HasValue && nightDate.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday)
        {
            return (rules.WeekendPrice.Value, "weekend_price");
        }

        return (rules.BasePrice, "base_price");
    }

    public PricingQuoteResult Calculate(
        ListingPricing rules,
        DateOnly checkIn,
        DateOnly checkOut,
        DateOnly quoteDate,
        decimal guestServiceFeePercent = DefaultGuestServiceFeePercent,
        decimal? currentOccupancyPercent = null)
    {
        if (checkIn >= checkOut)
        {
            throw new DomainException("check_in must be strictly before check_out.");
        }

        if (guestServiceFeePercent < 0m)
        {
            throw new DomainException("guest_service_fee_percent cannot be negative.");
        }

        var nightCount = checkOut.DayNumber - checkIn.DayNumber;
        var nights = new List<NightlyRateItem>(nightCount);
        long subtotalAmount = 0;

        for (var i = 0; i < nightCount; i++)
        {
            var date = checkIn.AddDays(i);
            var (rate, source) = ResolveNightRate(rules, date);
            nights.Add(new NightlyRateItem(date, rate, source));
            subtotalAmount = checked(subtotalAmount + rate);
        }

        var currency = rules.Currency;
        var accommodationSubtotal = Money.Of(subtotalAmount, currency);

        // Weekly (7..27) or Monthly (28+) discount — never stacked
        string? discountType = null;
        var stayDiscount = Money.Zero(currency);
        if (nightCount >= 28 && rules.MonthlyDiscountPercent > 0)
        {
            discountType = "monthly";
            stayDiscount = accommodationSubtotal.Percentage(rules.MonthlyDiscountPercent);
        }
        else if (nightCount >= 7 && rules.WeeklyDiscountPercent > 0)
        {
            discountType = "weekly";
            stayDiscount = accommodationSubtotal.Percentage(rules.WeeklyDiscountPercent);
        }

        var afterStayDiscount = accommodationSubtotal - stayDiscount;

        // Deterministic pluggable strategies
        var context = new PricingStrategyContext(
            rules,
            checkIn,
            checkOut,
            quoteDate,
            nightCount,
            currentOccupancyPercent,
            afterStayDiscount);

        var adjustments = new List<PricingAdjustment>();
        var runningAccommodation = afterStayDiscount;
        foreach (var strategy in _strategies)
        {
            var adjustment = strategy.Evaluate(context);
            if (adjustment is null)
            {
                continue;
            }

            adjustments.Add(adjustment);
            runningAccommodation += adjustment.Delta;
        }

        if (runningAccommodation.IsNegative)
        {
            runningAccommodation = Money.Zero(currency);
        }

        var cleaningFee = Money.Of(rules.CleaningFee, currency);
        var taxableBase = runningAccommodation + cleaningFee;
        var guestServiceFee = taxableBase.Percentage(guestServiceFeePercent);
        var total = taxableBase + guestServiceFee;

        return new PricingQuoteResult(
            nights,
            accommodationSubtotal,
            stayDiscount,
            discountType,
            adjustments,
            runningAccommodation,
            cleaningFee,
            guestServiceFee,
            total);
    }
}
