using Bogus;

namespace StayFlow.Seeder;

public sealed class SeedDatasetGenerator
{
    private static readonly string[] PropertyTypes = ["apartment", "house", "villa", "loft", "studio", "cabin"];
    private static readonly string[] RoomTypes = ["entire_place", "private_room", "shared_room"];
    private static readonly string[] CancellationPolicies = ["flexible", "moderate", "strict"];
    private static readonly string[] ResponseHints = ["within_an_hour", "within_hours", "within_a_day"];
    private static readonly int[] AllAmenityIds = Enumerable.Range(1, 20).ToArray();

    // Pre-computed BCrypt hash for "SeedPassword123!" so 100k generation stays sub-second.
    private const string SharedDemoPasswordHash = "$2a$12$KIX9x5dZ3k5pQp9R5z6hGe8u2m0F2F0tQ6kW1u4x0Y8Q6Y9j2R1qO";

    private readonly SeederOptions _options;
    private readonly DateOnly _anchorDate;
    private readonly DateTimeOffset _now;

    public SeedDatasetGenerator(SeederOptions options, DateTimeOffset? utcNow = null)
    {
        _options = options;
        _now = utcNow ?? new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        _anchorDate = DateOnly.FromDateTime(_now.UtcDateTime);
    }

    public (IReadOnlyList<SeedUserRow> Hosts, IReadOnlyList<SeedUserRow> Guests) GenerateUsers()
    {
        var faker = new Faker("en");
        faker.Random = new Randomizer(_options.Seed);

        var hosts = new List<SeedUserRow>(_options.HostCount);
        for (var i = 0; i < _options.HostCount; i++)
        {
            var id = DeterministicGuid(_options.Seed, 1, i);
            var city = CityCatalog.Cities[i % CityCatalog.Cities.Count];
            var first = faker.Name.FirstName();
            var last = faker.Name.LastName();
            var email = _options.DemoMode
                ? $"demo.host{i + 1}@stayflow.local"
                : $"host.{i + 1}.{_options.Seed}@stayflow.local";

            hosts.Add(new SeedUserRow(
                id,
                email,
                $"{first} {last}",
                SharedDemoPasswordHash,
                faker.Phone.PhoneNumber("+2010########"),
                $"https://cdn.stayflow.local/avatars/host-{i % 40}.jpg",
                faker.Lorem.Sentence(12),
                IsVerified: i % 5 != 0,
                IsHost: true,
                About: faker.Lorem.Paragraph(2),
                LanguagesJson: "[\"en\",\"ar\"]",
                ResponseTimeHint: ResponseHints[i % ResponseHints.Length],
                Work: faker.Name.JobTitle(),
                CityLocation: $"{city.Name}, {city.CountryCode}",
                PayoutToken: $"tok_seed_{i:D6}",
                PayoutLabel: $"Bank ****{(1000 + i % 9000):D4}",
                CreatedAt: _now.AddDays(-faker.Random.Int(30, 720))));
        }

        var guests = new List<SeedUserRow>(_options.GuestCount);
        for (var i = 0; i < _options.GuestCount; i++)
        {
            var id = DeterministicGuid(_options.Seed, 2, i);
            var first = faker.Name.FirstName();
            var last = faker.Name.LastName();
            var email = _options.DemoMode
                ? $"demo.guest{i + 1}@stayflow.local"
                : $"guest.{i + 1}.{_options.Seed}@stayflow.local";

            guests.Add(new SeedUserRow(
                id,
                email,
                $"{first} {last}",
                SharedDemoPasswordHash,
                faker.Phone.PhoneNumber("+2011########"),
                $"https://cdn.stayflow.local/avatars/guest-{i % 40}.jpg",
                faker.Lorem.Sentence(10),
                IsVerified: true,
                IsHost: false,
                About: string.Empty,
                LanguagesJson: "[\"en\"]",
                ResponseTimeHint: string.Empty,
                Work: string.Empty,
                CityLocation: string.Empty,
                PayoutToken: string.Empty,
                PayoutLabel: string.Empty,
                CreatedAt: _now.AddDays(-faker.Random.Int(10, 365))));
        }

        return (hosts, guests);
    }

    public IEnumerable<SeedBatch> GenerateListingBatches(
        IReadOnlyList<SeedUserRow> hosts,
        IReadOnlyList<SeedUserRow> guests)
    {
        var total = _options.ListingCount;
        var batchSize = _options.BatchSize;
        var totalBatches = (int)Math.Ceiling(total / (double)batchSize);

        for (var batchIdx = 0; batchIdx < totalBatches; batchIdx++)
        {
            var start = batchIdx * batchSize;
            var count = Math.Min(batchSize, total - start);

            var rng = new Randomizer(_options.Seed + batchIdx + 10_000);
            var faker = new Faker("en") { Random = rng };

            var listings = new List<SeedListingRow>(count);
            var photos = new List<SeedPhotoRow>(count * (_options.DemoMode ? 5 : 1));
            var calendarEntries = new List<SeedCalendarEntryRow>(count * SeederOptions.CalendarEntriesPerListing);
            var bookings = new List<SeedBookingRow>();
            var reviews = new List<SeedReviewRow>();

            for (var offset = 0; offset < count; offset++)
            {
                var idx = start + offset;
                var listingId = DeterministicGuid(_options.Seed, 3, idx);
                var host = hosts[idx % hosts.Count];
                var guest = guests[idx % guests.Count];
                var city = CityCatalog.Cities[idx % CityCatalog.Cities.Count];

                var lat = Math.Round(city.SwLat + rng.Double() * (city.NeLat - city.SwLat), 6);
                var lng = Math.Round(city.SwLng + rng.Double() * (city.NeLng - city.SwLng), 6);

                var propertyType = PropertyTypes[rng.Int(0, PropertyTypes.Length - 1)];
                var roomType = RoomTypes[rng.Int(0, RoomTypes.Length - 1)];
                var bedrooms = rng.Int(1, 5);
                var beds = Math.Max(bedrooms, rng.Int(bedrooms, bedrooms + 3));
                var maxGuests = Math.Clamp(beds * 2, 2, 12);
                var bathrooms = Math.Round((decimal)(rng.Int(2, 8) * 0.5), 1);

                var basePrice = rng.Int(40, 450) * 100L; // 4,000 - 45,000 cents ($40 - $450)
                var weekendPrice = (long)Math.Round(basePrice * 1.15m);
                var cleaningFee = rng.Int(15, 80) * 100L;
                var cancelPolicy = CancellationPolicies[idx % CancellationPolicies.Length];
                var instantBook = idx % 10 != 0;

                var amenityCount = rng.Int(4, 10);
                var amenities = AllAmenityIds.OrderBy(_ => rng.Int()).Take(amenityCount).OrderBy(x => x).ToArray();

                var title = $"{CultureInfoTitle(propertyType)} in {city.Name} #{idx + 1}";
                var slug = $"{city.Name.ToLowerInvariant().Replace(' ', '-')}-{propertyType}-{_options.Seed}-{idx + 1}";
                var coverPhotoUrl = $"https://cdn.stayflow.local/listings/{listingId:N}/cover-1024.jpg";

                // Generate 1-3 completed bookings + reviews for demo mode or every 5th listing at scale
                var generateEngagement = _options.DemoMode || idx % 5 == 0;
                var reviewCount = 0;
                var stars = new int[6];
                var sumRating = 0;

                if (generateEngagement)
                {
                    var engagementCount = _options.DemoMode ? 2 : 1;
                    for (var r = 0; r < engagementCount; r++)
                    {
                        var bookingId = DeterministicGuid(_options.Seed, 4, idx * 10 + r);
                        var checkIn = _anchorDate.AddDays(-60 + r * 14);
                        var checkOut = checkIn.AddDays(3);
                        var completedAt = _now.AddDays(-50 + r * 14);
                        var accommodation = basePrice * 3;
                        var guestFee = (long)Math.Round(accommodation * 0.12m);
                        var hostFee = (long)Math.Round(accommodation * 0.03m);

                        bookings.Add(new SeedBookingRow(
                            bookingId,
                            listingId,
                            guests[(idx + r) % guests.Count].Id,
                            host.Id,
                            checkIn,
                            checkOut,
                            2,
                            0,
                            0,
                            "completed",
                            $"SF{(idx + 1):D6}{r:D2}",
                            accommodation,
                            accommodation,
                            basePrice,
                            cleaningFee,
                            guestFee,
                            hostFee,
                            accommodation + cleaningFee + guestFee,
                            "[]",
                            cancelPolicy,
                            "Seeded booking snapshot policy.",
                            city.TimeZone,
                            new TimeOnly(15, 0),
                            new TimeOnly(11, 0),
                            completedAt.AddDays(-10),
                            completedAt.AddDays(-3),
                            completedAt,
                            completedAt.AddDays(-11)));

                        var overall = rng.Int(3, 5);
                        stars[overall]++;
                        sumRating += overall;
                        reviewCount++;

                        reviews.Add(new SeedReviewRow(
                            DeterministicGuid(_options.Seed, 5, idx * 10 + r),
                            bookingId,
                            listingId,
                            guests[(idx + r) % guests.Count].Id,
                            host.Id,
                            overall,
                            Math.Clamp(overall + rng.Int(-1, 1), 1, 5),
                            Math.Clamp(overall + rng.Int(-1, 1), 1, 5),
                            Math.Clamp(overall + rng.Int(-1, 1), 1, 5),
                            Math.Clamp(overall + rng.Int(-1, 1), 1, 5),
                            Math.Clamp(overall + rng.Int(-1, 1), 1, 5),
                            Math.Clamp(overall + rng.Int(-1, 1), 1, 5),
                            faker.Lorem.Sentence(14),
                            completedAt,
                            completedAt.AddHours(12)));
                    }
                }

                var avgRating = reviewCount == 0
                    ? 0m
                    : Math.Round((decimal)sumRating / reviewCount, 2);

                listings.Add(new SeedListingRow(
                    listingId,
                    host.Id,
                    title,
                    slug,
                    faker.Lorem.Paragraphs(2),
                    propertyType,
                    roomType,
                    maxGuests,
                    bedrooms,
                    beds,
                    bathrooms,
                    $"{rng.Int(1, 250)} {faker.Address.StreetName()}",
                    city.Name,
                    city.Region,
                    city.CountryCode,
                    faker.Address.ZipCode(),
                    lat,
                    lng,
                    city.TimeZone,
                    RuleSmoking: false,
                    RulePets: idx % 4 == 0,
                    RuleParties: false,
                    QuietHours: "22:00-08:00",
                    CancellationPolicy: cancelPolicy,
                    BasePrice: basePrice,
                    WeekendPrice: weekendPrice,
                    CleaningFee: cleaningFee,
                    WeeklyDiscountPercent: 10,
                    MonthlyDiscountPercent: 20,
                    InstantBook: instantBook,
                    AmenityIds: amenities,
                    CoverPhotoUrl: coverPhotoUrl,
                    AvgRating: avgRating,
                    RatingCount: reviewCount,
                    Stars1: stars[1],
                    Stars2: stars[2],
                    Stars3: stars[3],
                    Stars4: stars[4],
                    Stars5: stars[5],
                    CreatedAt: _now.AddDays(-rng.Int(5, 180))));

                var photoCount = _options.DemoMode ? 5 : 1;
                for (var p = 0; p < photoCount; p++)
                {
                    var imageId = DeterministicGuid(_options.Seed, 6, idx * 10 + p);
                    var lpId = DeterministicGuid(_options.Seed, 7, idx * 10 + p);
                    var prefix = $"listings/{listingId:N}/photo-{p}";
                    photos.Add(new SeedPhotoRow(
                        imageId,
                        lpId,
                        listingId,
                        host.Id,
                        p,
                        $"{prefix}-orig.jpg",
                        $"{prefix}-400.jpg",
                        $"{prefix}-1024.jpg",
                        $"{prefix}-1920.jpg",
                        p == 0 ? "Main living space" : $"Room view {p + 1}",
                        _now.AddDays(-rng.Int(5, 180))));
                }

                // 5 strictly disjoint future calendar entries per listing:
                // Slot k occupies [anchor + k*12 + offset, anchor + k*12 + offset + duration),
                // where offset in [0..2] and duration in [2..5] -> max end < (k+1)*12.
                for (var slot = 0; slot < SeederOptions.CalendarEntriesPerListing; slot++)
                {
                    var windowStart = _anchorDate.AddDays(3 + slot * 12 + rng.Int(0, 2));
                    var windowEnd = windowStart.AddDays(rng.Int(2, 5));
                    var isHostBlock = slot % 2 == 1;
                    Guid? calBookingId = null;

                    if (!isHostBlock && slot == 0)
                    {
                        var upcomingBookingId = DeterministicGuid(_options.Seed, 8, idx);
                        calBookingId = upcomingBookingId;

                        var accommodation = basePrice * (windowEnd.DayNumber - windowStart.DayNumber);
                        var guestFee = (long)Math.Round(accommodation * 0.12m);
                        var hostFee = (long)Math.Round(accommodation * 0.03m);

                        bookings.Add(new SeedBookingRow(
                            upcomingBookingId,
                            listingId,
                            guest.Id,
                            host.Id,
                            windowStart,
                            windowEnd,
                            2,
                            0,
                            0,
                            "confirmed",
                            $"UP{(idx + 1):D8}",
                            accommodation,
                            accommodation,
                            basePrice,
                            cleaningFee,
                            guestFee,
                            hostFee,
                            accommodation + cleaningFee + guestFee,
                            "[]",
                            cancelPolicy,
                            "Seeded upcoming booking policy.",
                            city.TimeZone,
                            new TimeOnly(15, 0),
                            new TimeOnly(11, 0),
                            _now.AddDays(-1),
                            null,
                            null,
                            _now.AddDays(-1)));
                    }

                    calendarEntries.Add(new SeedCalendarEntryRow(
                        DeterministicGuid(_options.Seed, 9, idx * 10 + slot),
                        listingId,
                        windowStart,
                        windowEnd,
                        isHostBlock ? "host_block" : "guest_booking",
                        calBookingId,
                        isHostBlock ? "seeded_maintenance" : null,
                        _now.AddDays(-1)));
                }
            }

            yield return new SeedBatch(listings, photos, calendarEntries, bookings, reviews);
        }
    }

    private static string CultureInfoTitle(string propertyType) => propertyType switch
    {
        "apartment" => "Sunny Apartment",
        "house" => "Charming House",
        "villa" => "Private Villa",
        "loft" => "Modern Loft",
        "studio" => "Cozy Studio",
        _ => "Scenic Cabin"
    };

    public static Guid DeterministicGuid(int seed, int salt, int index)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes[..4], seed);
        BitConverter.TryWriteBytes(bytes[4..8], salt);
        BitConverter.TryWriteBytes(bytes[8..12], index);
        BitConverter.TryWriteBytes(bytes[12..16], seed ^ (salt * 397) ^ index);
        return new Guid(bytes);
    }
}
