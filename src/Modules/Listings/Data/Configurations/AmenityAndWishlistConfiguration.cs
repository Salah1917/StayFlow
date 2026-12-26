using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Listings.Domain;

namespace StayFlow.Modules.Listings.Data.Configurations;

internal sealed class AmenityConfiguration : IEntityTypeConfiguration<Amenity>
{
    public void Configure(EntityTypeBuilder<Amenity> builder)
    {
        builder.ToTable("amenities");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Category).HasColumnName("category").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("ux_amenities_slug");

        builder.HasData(
            // Basics
            new Amenity(1, "Wi-Fi", "wifi", AmenityCategory.Basics),
            new Amenity(2, "Air Conditioning", "air-conditioning", AmenityCategory.Basics),
            new Amenity(3, "Heating", "heating", AmenityCategory.Basics),
            new Amenity(4, "Dedicated Workspace", "dedicated-workspace", AmenityCategory.Basics),
            new Amenity(5, "Washer", "washer", AmenityCategory.Basics),
            new Amenity(6, "TV", "tv", AmenityCategory.Basics),
            // Safety
            new Amenity(7, "Smoke Alarm", "smoke-alarm", AmenityCategory.Safety),
            new Amenity(8, "Carbon Monoxide Alarm", "co-alarm", AmenityCategory.Safety),
            new Amenity(9, "Fire Extinguisher", "fire-extinguisher", AmenityCategory.Safety),
            new Amenity(10, "First Aid Kit", "first-aid-kit", AmenityCategory.Safety),
            // Kitchen
            new Amenity(11, "Kitchen", "kitchen", AmenityCategory.Kitchen),
            new Amenity(12, "Refrigerator", "refrigerator", AmenityCategory.Kitchen),
            new Amenity(13, "Stove", "stove", AmenityCategory.Kitchen),
            new Amenity(14, "Coffee Maker", "coffee-maker", AmenityCategory.Kitchen),
            new Amenity(15, "Dishwasher", "dishwasher", AmenityCategory.Kitchen),
            // Outdoor
            new Amenity(16, "Pool", "pool", AmenityCategory.Outdoor),
            new Amenity(17, "Patio or Balcony", "patio-balcony", AmenityCategory.Outdoor),
            new Amenity(18, "Free Parking", "free-parking", AmenityCategory.Outdoor),
            new Amenity(19, "BBQ Grill", "bbq-grill", AmenityCategory.Outdoor),
            new Amenity(20, "Garden", "garden", AmenityCategory.Outdoor));
    }
}

internal sealed class ListingAmenityConfiguration : IEntityTypeConfiguration<ListingAmenity>
{
    public void Configure(EntityTypeBuilder<ListingAmenity> builder)
    {
        builder.ToTable("listing_amenities");
        builder.HasKey(x => new { x.ListingId, x.AmenityId });
        builder.Property(x => x.ListingId).HasColumnName("listing_id");
        builder.Property(x => x.AmenityId).HasColumnName("amenity_id");

        builder.HasOne(x => x.Amenity)
            .WithMany()
            .HasForeignKey(x => x.AmenityId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WishlistItemConfiguration : IEntityTypeConfiguration<WishlistItem>
{
    public void Configure(EntityTypeBuilder<WishlistItem> builder)
    {
        builder.ToTable("wishlist_items");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => new { x.UserId, x.ListingId })
            .IsUnique()
            .HasDatabaseName("ux_wishlist_items_user_listing");
    }
}
