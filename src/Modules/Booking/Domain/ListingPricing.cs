using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public sealed record SeasonalPriceRule(DateOnly From, DateOnly To, long Price);

public sealed record DatePriceOverride(DateOnly Date, long Price);

public sealed class ListingPricing : Entity<Guid>
{
    public const long MinNightlyPriceMinorUnits = 500;       // $5.00
    public const long MaxNightlyPriceMinorUnits = 2_500_000; // $25,000.00
    public const long MaxCleaningFeeMinorUnits = 500_000;    // $5,000.00

    private ListingPricing()
    {
        Currency = Money.DefaultCurrency;
    }

    private ListingPricing(Guid listingId, DateTimeOffset now)
        : base(listingId)
    {
        Currency = Money.DefaultCurrency;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid ListingId => Id;

    public long BasePrice { get; private set; }

    public long? WeekendPrice { get; private set; }

    public string Currency { get; private set; }

    public long CleaningFee { get; private set; }

    public int WeeklyDiscountPercent { get; private set; }

    public int MonthlyDiscountPercent { get; private set; }

    public List<SeasonalPriceRule> SeasonalRules { get; private set; } = [];

    public List<DatePriceOverride> DateOverrides { get; private set; } = [];

    public int? EarlyBirdMinDays { get; private set; }

    public int EarlyBirdDiscountPercent { get; private set; }

    public int? LastMinuteMaxDays { get; private set; }

    public int LastMinuteDiscountPercent { get; private set; }

    public int? OccupancyThresholdPercent { get; private set; }

    public int OccupancySurgePercent { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ListingPricing CreateOrUpdate(
        ListingPricing? existing,
        Guid listingId,
        long basePrice,
        long? weekendPrice,
        string currency,
        long cleaningFee,
        int weeklyDiscountPercent,
        int monthlyDiscountPercent,
        IReadOnlyList<SeasonalPriceRule> seasonalRules,
        IReadOnlyList<DatePriceOverride> dateOverrides,
        int? earlyBirdMinDays,
        int earlyBirdDiscountPercent,
        int? lastMinuteMaxDays,
        int lastMinuteDiscountPercent,
        int? occupancyThresholdPercent,
        int occupancySurgePercent,
        DateTimeOffset now)
    {
        ValidatePrice(basePrice, "base_price");
        if (weekendPrice.HasValue)
        {
            ValidatePrice(weekendPrice.Value, "weekend_price");
        }

        var normalizedCurrency = Money.Of(basePrice, currency).Currency;

        if (cleaningFee < 0 || cleaningFee > MaxCleaningFeeMinorUnits)
        {
            throw new DomainException($"cleaning_fee must be between 0 and {MaxCleaningFeeMinorUnits} minor units.");
        }

        if (weeklyDiscountPercent is < 0 or > 80)
        {
            throw new DomainException("weekly_discount_percent must be between 0 and 80.");
        }

        if (monthlyDiscountPercent is < 0 or > 80)
        {
            throw new DomainException("monthly_discount_percent must be between 0 and 80.");
        }

        var validatedSeasonal = ValidateSeasonalRules(seasonalRules);
        var validatedOverrides = ValidateDateOverrides(dateOverrides);

        ValidateStrategies(
            earlyBirdMinDays,
            earlyBirdDiscountPercent,
            lastMinuteMaxDays,
            lastMinuteDiscountPercent,
            occupancyThresholdPercent,
            occupancySurgePercent);

        var entity = existing ?? new ListingPricing(listingId, now);
        entity.BasePrice = basePrice;
        entity.WeekendPrice = weekendPrice;
        entity.Currency = normalizedCurrency;
        entity.CleaningFee = cleaningFee;
        entity.WeeklyDiscountPercent = weeklyDiscountPercent;
        entity.MonthlyDiscountPercent = monthlyDiscountPercent;
        entity.SeasonalRules = validatedSeasonal;
        entity.DateOverrides = validatedOverrides;
        entity.EarlyBirdMinDays = earlyBirdMinDays;
        entity.EarlyBirdDiscountPercent = earlyBirdDiscountPercent;
        entity.LastMinuteMaxDays = lastMinuteMaxDays;
        entity.LastMinuteDiscountPercent = lastMinuteDiscountPercent;
        entity.OccupancyThresholdPercent = occupancyThresholdPercent;
        entity.OccupancySurgePercent = occupancySurgePercent;
        entity.UpdatedAt = now;
        return entity;
    }

    private static void ValidatePrice(long price, string field)
    {
        if (price < MinNightlyPriceMinorUnits || price > MaxNightlyPriceMinorUnits)
        {
            throw new DomainException(
                $"{field} must be between {MinNightlyPriceMinorUnits} and {MaxNightlyPriceMinorUnits} minor units.");
        }
    }

    private static List<SeasonalPriceRule> ValidateSeasonalRules(IReadOnlyList<SeasonalPriceRule> rules)
    {
        var sorted = rules.OrderBy(r => r.From).ThenBy(r => r.To).ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            var current = sorted[i];
            if (current.From >= current.To)
            {
                throw new DomainException("Seasonal rule 'from' date must be strictly before 'to' date.");
            }
            ValidatePrice(current.Price, "seasonal_rule.price");

            if (i > 0 && sorted[i - 1].To > current.From)
            {
                throw new DomainException("Seasonal pricing rules cannot overlap.");
            }
        }

        return sorted;
    }

    private static List<DatePriceOverride> ValidateDateOverrides(IReadOnlyList<DatePriceOverride> overrides)
    {
        var seen = new HashSet<DateOnly>();
        var list = new List<DatePriceOverride>(overrides.Count);
        foreach (var item in overrides.OrderBy(o => o.Date))
        {
            if (!seen.Add(item.Date))
            {
                throw new DomainException($"Duplicate date override for {item.Date:yyyy-MM-dd}.");
            }
            ValidatePrice(item.Price, "date_override.price");
            list.Add(item);
        }

        return list;
    }

    private static void ValidateStrategies(
        int? earlyBirdMinDays,
        int earlyBirdDiscountPercent,
        int? lastMinuteMaxDays,
        int lastMinuteDiscountPercent,
        int? occupancyThresholdPercent,
        int occupancySurgePercent)
    {
        if (earlyBirdMinDays is < 1 or > 365)
        {
            throw new DomainException("early_bird_min_days must be between 1 and 365.");
        }
        if (earlyBirdDiscountPercent is < 0 or > 50)
        {
            throw new DomainException("early_bird_discount_percent must be between 0 and 50.");
        }

        if (lastMinuteMaxDays is < 0 or > 30)
        {
            throw new DomainException("last_minute_max_days must be between 0 and 30.");
        }
        if (lastMinuteDiscountPercent is < 0 or > 50)
        {
            throw new DomainException("last_minute_discount_percent must be between 0 and 50.");
        }

        if (earlyBirdMinDays.HasValue && lastMinuteMaxDays.HasValue && lastMinuteMaxDays.Value >= earlyBirdMinDays.Value)
        {
            throw new DomainException("last_minute_max_days must be less than early_bird_min_days.");
        }

        if (occupancyThresholdPercent is < 1 or > 100)
        {
            throw new DomainException("occupancy_threshold_percent must be between 1 and 100.");
        }
        if (occupancySurgePercent is < 0 or > 100)
        {
            throw new DomainException("occupancy_surge_percent must be between 0 and 100.");
        }
    }
}
