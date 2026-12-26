namespace StayFlow.Modules.Listings.Domain;

public enum ListingStatus
{
    Draft,
    Published,
    Unpublished
}

public enum AmenityCategory
{
    Basics,
    Safety,
    Kitchen,
    Outdoor
}

public static class ListingConstants
{
    public const int MinDescriptionLength = 50;
    public const int MinPhotosToPublish = 5;

    public static readonly string[] PropertyTypes =
    [
        "apartment", "house", "villa", "cabin", "loft", "studio", "townhouse", "guesthouse"
    ];

    public static readonly string[] RoomTypes =
    [
        "entire_place", "private_room", "shared_room"
    ];

    public static readonly string[] CancellationPolicies =
    [
        "flexible", "moderate", "strict"
    ];

    public static string GetCancellationPolicyText(string policy) => policy.ToLowerInvariant() switch
    {
        "flexible" => "Full refund up to 1 day before check-in. Otherwise the first night is non-refundable.",
        "moderate" => "Full refund up to 5 days before check-in. Otherwise 50% refund.",
        "strict" => "Full refund up to 14 days before check-in, 50% refund 7 to 13 days before, non-refundable within 7 days.",
        _ => string.Empty
    };
}
