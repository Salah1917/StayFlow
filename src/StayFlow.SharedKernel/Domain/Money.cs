using StayFlow.SharedKernel.Common;

namespace StayFlow.SharedKernel.Domain;

/// <summary>
/// Immutable monetary amount represented in integer minor units (e.g., cents)
/// paired with an uppercase 3-letter ISO-4217 currency code. Never uses float or double.
/// </summary>
public sealed class Money : ValueObject, IComparable<Money>
{
    public const string DefaultCurrency = "USD";

    private Money()
    {
        Currency = DefaultCurrency;
    }

    private Money(long amount, string currency)
    {
        Amount = amount;
        Currency = NormalizeAndValidateCurrency(currency);
    }

    /// <summary>Amount in integer minor units (for example, cents for USD).</summary>
    public long Amount { get; }

    /// <summary>Uppercase 3-letter ISO-4217 currency code.</summary>
    public string Currency { get; }

    public bool IsZero => Amount == 0;

    public bool IsPositive => Amount > 0;

    public bool IsNegative => Amount < 0;

    public static Money Of(long minorUnits, string currency = DefaultCurrency) => new(minorUnits, currency);

    public static Money FromMinorUnits(long minorUnits, string currency = DefaultCurrency) => new(minorUnits, currency);

    public static Money Zero(string currency = DefaultCurrency) => new(0, currency);

    public static Money NonNegative(long minorUnits, string currency = DefaultCurrency)
    {
        if (minorUnits < 0)
        {
            throw new DomainException($"Monetary amount cannot be negative ({minorUnits} {currency}).");
        }

        return new(minorUnits, currency);
    }

    public Money Negate() => new(checked(-Amount), Currency);

    public Money Abs() => new(Math.Abs(Amount), Currency);

    public Money Add(Money other)
    {
        Guard.ThrowIfNull(other, nameof(other));
        EnsureSameCurrency(other);
        return new(checked(Amount + other.Amount), Currency);
    }

    public Money Subtract(Money other)
    {
        Guard.ThrowIfNull(other, nameof(other));
        EnsureSameCurrency(other);
        return new(checked(Amount - other.Amount), Currency);
    }

    public Money Multiply(decimal factor)
    {
        var rounded = Math.Round(Amount * factor, 0, MidpointRounding.AwayFromZero);
        return new(checked((long)rounded), Currency);
    }

    public Money Percentage(decimal percent)
    {
        if (percent < 0m)
        {
            throw new DomainException($"Percentage cannot be negative ({percent}).");
        }

        return Multiply(percent / 100m);
    }

    public int CompareTo(Money? other)
    {
        if (other is null)
        {
            return 1;
        }

        EnsureSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    public static Money operator +(Money left, Money right)
    {
        Guard.ThrowIfNull(left, nameof(left));
        return left.Add(right);
    }

    public static Money operator -(Money left, Money right)
    {
        Guard.ThrowIfNull(left, nameof(left));
        return left.Subtract(right);
    }

    public static Money operator -(Money value)
    {
        Guard.ThrowIfNull(value, nameof(value));
        return value.Negate();
    }

    public static bool operator <(Money left, Money right)
    {
        Guard.ThrowIfNull(left, nameof(left));
        return left.CompareTo(right) < 0;
    }

    public static bool operator <=(Money left, Money right)
    {
        Guard.ThrowIfNull(left, nameof(left));
        return left.CompareTo(right) <= 0;
    }

    public static bool operator >(Money left, Money right)
    {
        Guard.ThrowIfNull(left, nameof(left));
        return left.CompareTo(right) > 0;
    }

    public static bool operator >=(Money left, Money right)
    {
        Guard.ThrowIfNull(left, nameof(left));
        return left.CompareTo(right) >= 0;
    }

    public override string ToString() => $"{Amount} {Currency}";

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Amount;
        yield return Currency;
    }

    private void EnsureSameCurrency(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
        {
            throw new DomainException(
                $"Currency mismatch: cannot combine {Currency} with {other.Currency}.");
        }
    }

    private static string NormalizeAndValidateCurrency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            throw new DomainException("Currency code is required.");
        }

        var normalized = currency.Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException($"Currency code '{currency}' must be a 3-letter ISO-4217 code.");
        }

        return normalized;
    }
}
