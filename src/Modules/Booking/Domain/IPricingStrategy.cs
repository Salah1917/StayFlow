using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public sealed record PricingStrategyContext(
    ListingPricing Rules,
    DateOnly CheckIn,
    DateOnly CheckOut,
    DateOnly QuoteDate,
    int Nights,
    decimal? CurrentOccupancyPercent,
    Money BaseSubtotalAfterStayDiscount);

public sealed record PricingAdjustment(
    string Code,
    string Description,
    Money Delta);

/// <summary>
/// Pluggable dynamic pricing rule applied deterministically by <see cref="PricingCalculator"/>.
/// </summary>
public interface IPricingStrategy
{
    int Order { get; }

    string Code { get; }

    PricingAdjustment? Evaluate(PricingStrategyContext context);
}

public sealed class EarlyBirdDiscountStrategy : IPricingStrategy
{
    public int Order => 10;

    public string Code => "early_bird_discount";

    public PricingAdjustment? Evaluate(PricingStrategyContext context)
    {
        var rules = context.Rules;
        if (!rules.EarlyBirdMinDays.HasValue || rules.EarlyBirdDiscountPercent <= 0)
        {
            return null;
        }

        var daysInAdvance = context.CheckIn.DayNumber - context.QuoteDate.DayNumber;
        if (daysInAdvance < rules.EarlyBirdMinDays.Value)
        {
            return null;
        }

        var discount = context.BaseSubtotalAfterStayDiscount.Percentage(rules.EarlyBirdDiscountPercent);
        if (discount.IsZero)
        {
            return null;
        }

        return new PricingAdjustment(
            Code,
            $"Early-bird discount ({rules.EarlyBirdDiscountPercent}% for booking {rules.EarlyBirdMinDays.Value}+ days ahead)",
            discount.Negate());
    }
}

public sealed class LastMinuteDiscountStrategy : IPricingStrategy
{
    public int Order => 20;

    public string Code => "last_minute_discount";

    public PricingAdjustment? Evaluate(PricingStrategyContext context)
    {
        var rules = context.Rules;
        if (!rules.LastMinuteMaxDays.HasValue || rules.LastMinuteDiscountPercent <= 0)
        {
            return null;
        }

        var daysUntilCheckIn = context.CheckIn.DayNumber - context.QuoteDate.DayNumber;
        if (daysUntilCheckIn < 0 || daysUntilCheckIn > rules.LastMinuteMaxDays.Value)
        {
            return null;
        }

        var discount = context.BaseSubtotalAfterStayDiscount.Percentage(rules.LastMinuteDiscountPercent);
        if (discount.IsZero)
        {
            return null;
        }

        return new PricingAdjustment(
            Code,
            $"Last-minute discount ({rules.LastMinuteDiscountPercent}% for booking within {rules.LastMinuteMaxDays.Value} days)",
            discount.Negate());
    }
}

public sealed class OccupancySurgeStrategy : IPricingStrategy
{
    public int Order => 30;

    public string Code => "occupancy_surge";

    public PricingAdjustment? Evaluate(PricingStrategyContext context)
    {
        var rules = context.Rules;
        if (!rules.OccupancyThresholdPercent.HasValue ||
            rules.OccupancySurgePercent <= 0 ||
            !context.CurrentOccupancyPercent.HasValue)
        {
            return null;
        }

        if (context.CurrentOccupancyPercent.Value < rules.OccupancyThresholdPercent.Value)
        {
            return null;
        }

        var surge = context.BaseSubtotalAfterStayDiscount.Percentage(rules.OccupancySurgePercent);
        if (surge.IsZero)
        {
            return null;
        }

        return new PricingAdjustment(
            Code,
            $"High-occupancy surge (+{rules.OccupancySurgePercent}% at >= {rules.OccupancyThresholdPercent.Value}% occupancy)",
            surge);
    }
}
