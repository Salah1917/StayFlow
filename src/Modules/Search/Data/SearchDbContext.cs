using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Search.Domain;

namespace StayFlow.Modules.Search.Data;

public sealed class SearchDbContext : DbContext
{
    public const string SchemaName = "search";

    public SearchDbContext(DbContextOptions<SearchDbContext> options) : base(options)
    {
    }

    public DbSet<ListingIndexEntry> ListingIndex => Set<ListingIndexEntry>();
    public DbSet<SeededPlace> Places => Set<SeededPlace>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.Entity<ListingIndexEntry>(entity =>
        {
            entity.ToTable("listing_index");
            entity.HasKey(x => x.ListingId);
            entity.Property(x => x.ListingId).HasColumnName("listing_id").ValueGeneratedNever();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(120).IsRequired();
            entity.Property(x => x.Location).HasColumnName("location").HasColumnType("geography(Point, 4326)").IsRequired();
            entity.Property(x => x.PropertyType).HasColumnName("property_type").HasMaxLength(40).IsRequired();
            entity.Property(x => x.RoomType).HasColumnName("room_type").HasMaxLength(40).IsRequired();
            entity.Property(x => x.MaxGuests).HasColumnName("max_guests").IsRequired();
            entity.Property(x => x.Bedrooms).HasColumnName("bedrooms").IsRequired();
            entity.Property(x => x.BasePrice).HasColumnName("base_price").IsRequired();
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(x => x.AvgRating).HasColumnName("avg_rating").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.RatingCount).HasColumnName("rating_count").IsRequired();
            entity.Property(x => x.AmenityIds).HasColumnName("amenity_ids").HasColumnType("integer[]").IsRequired();
            entity.Property(x => x.CoverPhotoUrl).HasColumnName("cover_photo_url").HasMaxLength(2048);
            entity.Property(x => x.InstantBook).HasColumnName("instant_book").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.Ignore(x => x.Latitude);
            entity.Ignore(x => x.Longitude);

            entity.HasIndex(x => x.Location).HasMethod("gist").HasDatabaseName("ix_listing_index_location_gist");
            entity.HasIndex(x => x.AmenityIds).HasMethod("gin").HasDatabaseName("ix_listing_index_amenities_gin");
            entity.HasIndex(x => x.BasePrice).HasDatabaseName("ix_listing_index_base_price");
            entity.HasIndex(x => x.AvgRating).HasDatabaseName("ix_listing_index_avg_rating");
        });

        modelBuilder.Entity<SeededPlace>(entity =>
        {
            entity.ToTable("places");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
            entity.Property(x => x.CountryCode).HasColumnName("country_code").HasMaxLength(2).IsRequired();
            entity.Property(x => x.Lat).HasColumnName("lat").IsRequired();
            entity.Property(x => x.Lng).HasColumnName("lng").IsRequired();
            entity.Property(x => x.SwLat).HasColumnName("sw_lat").IsRequired();
            entity.Property(x => x.SwLng).HasColumnName("sw_lng").IsRequired();
            entity.Property(x => x.NeLat).HasColumnName("ne_lat").IsRequired();
            entity.Property(x => x.NeLng).HasColumnName("ne_lng").IsRequired();
            entity.HasIndex(x => x.Name).HasDatabaseName("ix_places_name");

            entity.HasData(
                new SeededPlace { Id = 1, Name = "Cairo", CountryCode = "EG", Lat = 30.0444, Lng = 31.2357, SwLat = 29.85, SwLng = 31.05, NeLat = 30.20, NeLng = 31.45 },
                new SeededPlace { Id = 2, Name = "Alexandria", CountryCode = "EG", Lat = 31.2001, Lng = 29.9187, SwLat = 31.10, SwLng = 29.80, NeLat = 31.32, NeLng = 30.05 },
                new SeededPlace { Id = 3, Name = "Sharm El Sheikh", CountryCode = "EG", Lat = 27.9158, Lng = 34.3300, SwLat = 27.80, SwLng = 34.20, NeLat = 28.05, NeLng = 34.45 },
                new SeededPlace { Id = 4, Name = "Hurghada", CountryCode = "EG", Lat = 27.2579, Lng = 33.8116, SwLat = 27.10, SwLng = 33.70, NeLat = 27.40, NeLng = 33.95 },
                new SeededPlace { Id = 5, Name = "Luxor", CountryCode = "EG", Lat = 25.6872, Lng = 32.6396, SwLat = 25.55, SwLng = 32.50, NeLat = 25.80, NeLng = 32.75 },
                new SeededPlace { Id = 6, Name = "Dubai", CountryCode = "AE", Lat = 25.2048, Lng = 55.2708, SwLat = 24.95, SwLng = 55.05, NeLat = 25.40, NeLng = 55.55 },
                new SeededPlace { Id = 7, Name = "London", CountryCode = "GB", Lat = 51.5072, Lng = -0.1276, SwLat = 51.30, SwLng = -0.45, NeLat = 51.68, NeLng = 0.20 },
                new SeededPlace { Id = 8, Name = "Paris", CountryCode = "FR", Lat = 48.8566, Lng = 2.3522, SwLat = 48.75, SwLng = 2.20, NeLat = 48.95, NeLng = 2.50 },
                new SeededPlace { Id = 9, Name = "New York", CountryCode = "US", Lat = 40.7128, Lng = -74.0060, SwLat = 40.55, SwLng = -74.20, NeLat = 40.90, NeLng = -73.75 },
                new SeededPlace { Id = 10, Name = "Istanbul", CountryCode = "TR", Lat = 41.0082, Lng = 28.9784, SwLat = 40.85, SwLng = 28.70, NeLat = 41.20, NeLng = 29.25 });
        });

        base.OnModelCreating(modelBuilder);
    }
}
