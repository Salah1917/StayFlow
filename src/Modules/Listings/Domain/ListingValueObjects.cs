using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Listings.Domain;

public sealed class ListingAddress : ValueObject
{
    private ListingAddress()
    {
        Line1 = string.Empty;
        City = string.Empty;
        Region = string.Empty;
        Country = string.Empty;
        PostalCode = string.Empty;
    }

    public ListingAddress(string line1, string city, string region, string country, string postalCode)
    {
        if (string.IsNullOrWhiteSpace(line1))
        {
            throw new DomainException("Address line1 is required.");
        }
        if (string.IsNullOrWhiteSpace(city))
        {
            throw new DomainException("Address city is required.");
        }
        if (string.IsNullOrWhiteSpace(country) || country.Trim().Length != 2)
        {
            throw new DomainException("Address country must be a 2-letter ISO code.");
        }

        Line1 = line1.Trim();
        City = city.Trim();
        Region = (region ?? string.Empty).Trim();
        Country = country.Trim().ToUpperInvariant();
        PostalCode = (postalCode ?? string.Empty).Trim();
    }

    public string Line1 { get; }
    public string City { get; }
    public string Region { get; }
    public string Country { get; }
    public string PostalCode { get; }

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Line1;
        yield return City;
        yield return Region;
        yield return Country;
        yield return PostalCode;
    }
}

public sealed class HouseRules : ValueObject
{
    private HouseRules()
    {
        QuietHours = string.Empty;
    }

    public HouseRules(bool smoking, bool pets, bool parties, string? quietHours)
    {
        Smoking = smoking;
        Pets = pets;
        Parties = parties;
        QuietHours = (quietHours ?? string.Empty).Trim();
    }

    public bool Smoking { get; }
    public bool Pets { get; }
    public bool Parties { get; }
    public string QuietHours { get; }

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Smoking;
        yield return Pets;
        yield return Parties;
        yield return QuietHours;
    }
}

/// <summary>
/// Produces a deterministic approximate coordinate within ~150-250 meters of
/// the exact listing coordinate so public responses never leak exact location.
/// </summary>
public static class ApproximateLocationCalculator
{
    public static (double Lat, double Lng) Obscure(Guid listingId, double exactLat, double exactLng)
    {
        var bytes = listingId.ToByteArray();
        var angleRadians = (BitConverter.ToUInt32(bytes, 0) % 360) * Math.PI / 180.0;
        var distanceMeters = 140.0 + (BitConverter.ToUInt32(bytes, 4) % 120); // 140..259m (<300m)

        const double earthRadiusMeters = 6_371_000.0;
        var latOffsetDeg = (distanceMeters * Math.Cos(angleRadians) / earthRadiusMeters) * (180.0 / Math.PI);
        var cosLat = Math.Max(0.01, Math.Cos(exactLat * Math.PI / 180.0));
        var lngOffsetDeg = (distanceMeters * Math.Sin(angleRadians) / (earthRadiusMeters * cosLat)) * (180.0 / Math.PI);

        var approxLat = Math.Clamp(Math.Round(exactLat + latOffsetDeg, 4), -90.0, 90.0);
        var approxLng = Math.Clamp(Math.Round(exactLng + lngOffsetDeg, 4), -180.0, 180.0);
        return (approxLat, approxLng);
    }
}
