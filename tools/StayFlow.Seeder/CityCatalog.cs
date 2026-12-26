namespace StayFlow.Seeder;

public sealed record CityDefinition(
    string Name,
    string Region,
    string CountryCode,
    string TimeZone,
    double SwLat,
    double SwLng,
    double NeLat,
    double NeLng);

public static class CityCatalog
{
    public static IReadOnlyList<CityDefinition> Cities { get; } =
    [
        new("Cairo", "Cairo Governorate", "EG", "Africa/Cairo", 29.85, 31.05, 30.20, 31.45),
        new("Alexandria", "Alexandria Governorate", "EG", "Africa/Cairo", 31.10, 29.80, 31.32, 30.05),
        new("Sharm El Sheikh", "South Sinai", "EG", "Africa/Cairo", 27.80, 34.20, 28.05, 34.45),
        new("Hurghada", "Red Sea", "EG", "Africa/Cairo", 27.10, 33.70, 27.40, 33.95),
        new("Luxor", "Luxor Governorate", "EG", "Africa/Cairo", 25.55, 32.50, 25.80, 32.75),
        new("Dubai", "Dubai", "AE", "Asia/Dubai", 24.95, 55.05, 25.40, 55.55),
        new("London", "Greater London", "GB", "Europe/London", 51.30, -0.45, 51.68, 0.20),
        new("Paris", "Ile-de-France", "FR", "Europe/Paris", 48.75, 2.20, 48.95, 2.50),
        new("New York", "New York", "US", "America/New_York", 40.55, -74.20, 40.90, -73.75),
        new("Istanbul", "Istanbul", "TR", "Europe/Istanbul", 40.85, 28.70, 41.20, 29.25),
        new("Barcelona", "Catalonia", "ES", "Europe/Madrid", 41.32, 2.05, 41.47, 2.23),
        new("Rome", "Lazio", "IT", "Europe/Rome", 41.80, 12.38, 41.98, 12.60),
        new("Lisbon", "Lisbon", "PT", "Europe/Lisbon", 38.68, -9.23, 38.80, -9.08),
        new("Berlin", "Berlin", "DE", "Europe/Berlin", 52.40, 13.20, 52.62, 13.55),
        new("Tokyo", "Tokyo", "JP", "Asia/Tokyo", 35.58, 139.58, 35.78, 139.85),
        new("Amsterdam", "North Holland", "NL", "Europe/Amsterdam", 52.31, 4.78, 52.43, 5.01)
    ];
}
