using StayFlow.Seeder;

namespace StayFlow.UnitTests.Seeder;

public sealed class SeederTests
{
    [Fact]
    public void OptionsParser_supports_demo_listings_and_rejects_invalid_arguments()
    {
        Assert.True(SeederOptionsParser.TryParse(["--demo"], out var demoOpts, out var err));
        Assert.Null(err);
        Assert.True(demoOpts.DemoMode);
        Assert.Equal(20, demoOpts.ListingCount);
        Assert.Equal(5, demoOpts.HostCount);

        Assert.True(SeederOptionsParser.TryParse(["--listings", "100000", "--seed", "99"], out var scaleOpts, out _));
        Assert.False(scaleOpts.DemoMode);
        Assert.Equal(100_000, scaleOpts.ListingCount);
        Assert.Equal(99, scaleOpts.Seed);
        Assert.Equal(4_000, scaleOpts.HostCount);

        Assert.False(SeederOptionsParser.TryParse(["--listings", "-5"], out _, out var invalidCount));
        Assert.NotNull(invalidCount);

        Assert.False(SeederOptionsParser.TryParse(["--unknown-flag"], out _, out var unknownErr));
        Assert.NotNull(unknownErr);
    }

    [Fact]
    public void CityCatalog_contains_10_to_20_cities_with_valid_bounding_boxes()
    {
        Assert.InRange(CityCatalog.Cities.Count, 10, 20);

        foreach (var city in CityCatalog.Cities)
        {
            Assert.InRange(city.SwLat, -90, 90);
            Assert.InRange(city.NeLat, -90, 90);
            Assert.InRange(city.SwLng, -180, 180);
            Assert.InRange(city.NeLng, -180, 180);
            Assert.True(city.SwLat < city.NeLat, $"Invalid lat bounds for {city.Name}");
            Assert.True(city.SwLng < city.NeLng, $"Invalid lng bounds for {city.Name}");
            Assert.Equal(2, city.CountryCode.Length);
        }
    }

    [Fact]
    public void DatasetGenerator_is_deterministic_keeps_coords_inside_city_bounds_and_avoids_overlapping_calendar_entries()
    {
        var options = new SeederOptions(
            DemoMode: false,
            ListingCount: 100,
            Seed: 4242,
            BatchSize: 50,
            DryRun: true,
            ShowHelp: false,
            PostgresConnectionString: null,
            SqlServerConnectionString: null);

        var gen1 = new SeedDatasetGenerator(options);
        var (hosts1, guests1) = gen1.GenerateUsers();
        var batches1 = gen1.GenerateListingBatches(hosts1, guests1).ToList();

        var gen2 = new SeedDatasetGenerator(options);
        var (hosts2, guests2) = gen2.GenerateUsers();
        var batches2 = gen2.GenerateListingBatches(hosts2, guests2).ToList();

        Assert.Equal(hosts1.Select(h => h.Id), hosts2.Select(h => h.Id));
        Assert.Equal(
            batches1.SelectMany(b => b.Listings).Select(l => (l.Id, l.Latitude, l.Longitude)),
            batches2.SelectMany(b => b.Listings).Select(l => (l.Id, l.Latitude, l.Longitude)));

        var allListings = batches1.SelectMany(b => b.Listings).ToList();
        var allCalendar = batches1.SelectMany(b => b.CalendarEntries).ToList();

        Assert.Equal(100, allListings.Count);
        Assert.Equal(500, allCalendar.Count); // 5 entries per listing -> 500k at 100k listings

        var cityByName = CityCatalog.Cities.ToDictionary(c => c.Name);
        foreach (var l in allListings)
        {
            var city = cityByName[l.City];
            Assert.InRange(l.Latitude, city.SwLat, city.NeLat);
            Assert.InRange(l.Longitude, city.SwLng, city.NeLng);
            Assert.NotEmpty(l.AmenityIds);
            Assert.True(l.BasePrice > 0);
        }

        // Verify zero overlapping calendar ranges per listing (matches booking.no_overlapping_entries)
        foreach (var group in allCalendar.GroupBy(c => c.ListingId))
        {
            var ordered = group.OrderBy(c => c.CheckIn).ToList();
            Assert.Equal(5, ordered.Count);
            for (var i = 1; i < ordered.Count; i++)
            {
                Assert.True(
                    ordered[i - 1].CheckOut <= ordered[i].CheckIn,
                    $"Overlapping calendar entries for listing {group.Key}");
            }
        }
    }
}
