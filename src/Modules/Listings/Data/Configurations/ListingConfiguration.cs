using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Listings.Domain;

namespace StayFlow.Modules.Listings.Data.Configurations;

internal sealed class ListingConfiguration : IEntityTypeConfiguration<Listing>
{
    public void Configure(EntityTypeBuilder<Listing> builder)
    {
        builder.ToTable("listings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(Listing.MaxTitleLength).IsRequired();
        builder.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(120).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("ux_listings_slug");

        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(Listing.MaxDescriptionLength).IsRequired();
        builder.Property(x => x.PropertyType).HasColumnName("property_type").HasMaxLength(40).IsRequired();
        builder.Property(x => x.RoomType).HasColumnName("room_type").HasMaxLength(40).IsRequired();
        builder.Property(x => x.MaxGuests).HasColumnName("max_guests").IsRequired();
        builder.Property(x => x.Bedrooms).HasColumnName("bedrooms").IsRequired();
        builder.Property(x => x.Beds).HasColumnName("beds").IsRequired();
        builder.Property(x => x.Bathrooms).HasColumnName("bathrooms").HasPrecision(4, 1).IsRequired();

        builder.OwnsOne(x => x.Address, addr =>
        {
            addr.Property(a => a.Line1).HasColumnName("address_line1").HasMaxLength(200).IsRequired();
            addr.Property(a => a.City).HasColumnName("address_city").HasMaxLength(100).IsRequired();
            addr.Property(a => a.Region).HasColumnName("address_region").HasMaxLength(100).IsRequired();
            addr.Property(a => a.Country).HasColumnName("address_country").HasMaxLength(2).IsRequired();
            addr.Property(a => a.PostalCode).HasColumnName("address_postal_code").HasMaxLength(30).IsRequired();
        });

        builder.Property(x => x.Location)
            .HasColumnName("location")
            .HasColumnType("geography(Point, 4326)")
            .IsRequired();
        builder.HasIndex(x => x.Location).HasMethod("gist").HasDatabaseName("ix_listings_location_gist");

        builder.Property(x => x.TimeZone).HasColumnName("time_zone").HasMaxLength(80).IsRequired();

        builder.OwnsOne(x => x.HouseRules, rules =>
        {
            rules.Property(r => r.Smoking).HasColumnName("rule_smoking").IsRequired();
            rules.Property(r => r.Pets).HasColumnName("rule_pets").IsRequired();
            rules.Property(r => r.Parties).HasColumnName("rule_parties").IsRequired();
            rules.Property(r => r.QuietHours).HasColumnName("rule_quiet_hours").HasMaxLength(50).IsRequired();
        });

        builder.Property(x => x.CancellationPolicy).HasColumnName("cancellation_policy").HasMaxLength(30).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.UnpublishedReason).HasColumnName("unpublished_reason").HasMaxLength(500);
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(x => x.PublishedAt).HasColumnName("published_at");

        builder.Ignore(x => x.Latitude);
        builder.Ignore(x => x.Longitude);

        builder.HasMany(x => x.Amenities)
            .WithOne()
            .HasForeignKey(a => a.ListingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Amenities).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasQueryFilter(x => x.DeletedAt == null);
        builder.HasIndex(x => new { x.HostId, x.Status }).HasDatabaseName("ix_listings_host_status");
    }
}
