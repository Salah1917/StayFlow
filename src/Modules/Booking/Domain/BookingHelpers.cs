using System.Security.Cryptography;

namespace StayFlow.Modules.Booking.Domain;

/// <summary>
/// Generates 12-character RFC 4648 base32 confirmation codes (reusing the LMS pattern).
/// </summary>
public static class ConfirmationCodeGenerator
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Generate()
    {
        Span<char> chars = stackalloc char[12];
        Span<byte> random = stackalloc byte[12];
        RandomNumberGenerator.Fill(random);

        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[random[i] & 31];
        }

        return new string(chars);
    }
}

public static class BookingTimeZoneHelper
{
    public static TimeZoneInfo ResolveTimeZone(string ianaTimeZone)
    {
        if (string.IsNullOrWhiteSpace(ianaTimeZone))
        {
            return TimeZoneInfo.Utc;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(ianaTimeZone.Trim(), out var tz)
            ? tz
            : TimeZoneInfo.Utc;
    }

    public static DateTimeOffset ToUtcInstant(DateOnly date, TimeOnly time, string ianaTimeZone)
    {
        var tz = ResolveTimeZone(ianaTimeZone);
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);

        if (tz.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        var offset = tz.IsAmbiguousTime(local)
            ? tz.GetAmbiguousTimeOffsets(local).Min()
            : tz.GetUtcOffset(local);

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static DateOnly TodayInTimeZone(DateTimeOffset utcNow, string ianaTimeZone)
    {
        var tz = ResolveTimeZone(ianaTimeZone);
        var local = TimeZoneInfo.ConvertTime(utcNow, tz);
        return DateOnly.FromDateTime(local.DateTime);
    }
}
