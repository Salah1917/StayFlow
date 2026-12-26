using StayFlow.SharedKernel.Domain;

namespace StayFlow.UnitTests.SharedKernel;

public sealed class MoneyTests
{
    [Fact]
    public void Of_normalizes_currency_to_uppercase_and_preserves_minor_units()
    {
        var money = Money.Of(1250, " usd ");

        Assert.Equal(1250L, money.Amount);
        Assert.Equal("USD", money.Currency);
        Assert.True(money.IsPositive);
        Assert.False(money.IsZero);
        Assert.False(money.IsNegative);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("US")]
    [InlineData("USDD")]
    [InlineData("12A")]
    public void Of_rejects_invalid_currency_codes(string currency)
    {
        Assert.Throws<DomainException>(() => Money.Of(100, currency));
    }

    [Fact]
    public void NonNegative_rejects_negative_amounts()
    {
        Assert.Throws<DomainException>(() => Money.NonNegative(-1, "USD"));
        Assert.Equal(0L, Money.NonNegative(0, "USD").Amount);
    }

    [Fact]
    public void Addition_and_subtraction_combine_same_currency_amounts()
    {
        var a = Money.Of(8000, "USD");
        var b = Money.Of(2500, "USD");

        Assert.Equal(Money.Of(10500, "USD"), a + b);
        Assert.Equal(Money.Of(5500, "USD"), a - b);
        Assert.Equal(Money.Of(-8000, "USD"), -a);
        Assert.Equal(Money.Of(8000, "USD"), (-a).Abs());
    }

    [Fact]
    public void Arithmetic_with_mismatched_currencies_throws_DomainException()
    {
        var usd = Money.Of(1000, "USD");
        var eur = Money.Of(1000, "EUR");

        Assert.Throws<DomainException>(() => _ = usd + eur);
        Assert.Throws<DomainException>(() => _ = usd - eur);
        Assert.Throws<DomainException>(() => _ = usd < eur);
    }

    [Fact]
    public void Percentage_and_Multiply_round_away_from_zero_in_minor_units()
    {
        var baseAmount = Money.Of(1005, "USD");

        // 1005 * 0.12 = 120.6 -> 121
        Assert.Equal(Money.Of(121, "USD"), baseAmount.Percentage(12m));
        // 1005 * 0.50 = 502.5 -> 503
        Assert.Equal(Money.Of(503, "USD"), baseAmount.Multiply(0.5m));
    }

    [Fact]
    public void Comparison_operators_compare_same_currency_amounts()
    {
        var low = Money.Of(500, "USD");
        var high = Money.Of(1500, "USD");

        Assert.True(low < high);
        Assert.True(low <= high);
        Assert.True(high > low);
        Assert.True(high >= low);
        Assert.Equal(Money.Of(500, "USD"), low);
    }
}
