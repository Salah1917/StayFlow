using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Media.Domain;

namespace StayFlow.Modules.Media.Data;

public sealed class MediaDbContext : DbContext
{
    public MediaDbContext(DbContextOptions<MediaDbContext> options) : base(options)
    {
    }

    public DbSet<ImageAsset> Images => Set<ImageAsset>();
    public DbSet<ImageVariant> ImageVariants => Set<ImageVariant>();
    public DbSet<ListingPhoto> ListingPhotos => Set<ListingPhoto>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("media");

        modelBuilder.Entity<ImageAsset>(entity =>
        {
            entity.ToTable("images");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(e => e.OwnerId).HasColumnName("owner_id").IsRequired();
            entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(e => e.OriginalFileName).HasColumnName("original_file_name").HasMaxLength(ImageAsset.MaxFileNameLength).IsRequired();
            entity.Property(e => e.ContentType).HasColumnName("content_type").HasMaxLength(ImageAsset.MaxContentTypeLength).IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
            entity.Property(e => e.OriginalObjectKey).HasColumnName("original_object_key").HasMaxLength(ImageAsset.MaxKeyLength).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasMany(e => e.Variants)
                .WithOne()
                .HasForeignKey(v => v.ImageAssetId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(e => e.Variants).UsePropertyAccessMode(PropertyAccessMode.Field);

            entity.HasIndex(e => e.OwnerId).HasDatabaseName("ix_images_owner_id");
        });

        modelBuilder.Entity<ImageVariant>(entity =>
        {
            entity.ToTable("image_variants");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(e => e.ImageAssetId).HasColumnName("image_asset_id").IsRequired();
            entity.Property(e => e.Label).HasColumnName("label").HasMaxLength(50).IsRequired();
            entity.Property(e => e.Width).HasColumnName("width").IsRequired();
            entity.Property(e => e.Height).HasColumnName("height").IsRequired();
            entity.Property(e => e.ObjectKey).HasColumnName("object_key").HasMaxLength(ImageAsset.MaxKeyLength).IsRequired();

            entity.HasIndex(e => new { e.ImageAssetId, e.Label }).IsUnique().HasDatabaseName("ux_image_variants_asset_label");
        });

        modelBuilder.Entity<ListingPhoto>(entity =>
        {
            entity.ToTable("listing_photos");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(e => e.ListingId).HasColumnName("listing_id").IsRequired();
            entity.Property(e => e.HostId).HasColumnName("host_id").IsRequired();
            entity.Property(e => e.ImageAssetId).HasColumnName("image_asset_id").IsRequired();
            entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
            entity.Property(e => e.Caption).HasColumnName("caption").HasMaxLength(ListingPhoto.MaxCaptionLength);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.Ignore(e => e.IsCover);

            entity.HasOne(e => e.ImageAsset)
                .WithMany()
                .HasForeignKey(e => e.ImageAssetId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.ListingId, e.SortOrder })
                .HasDatabaseName("ix_listing_photos_listing_sort");
            entity.HasIndex(e => e.ImageAssetId)
                .IsUnique()
                .HasDatabaseName("ux_listing_photos_image_asset");
        });

        base.OnModelCreating(modelBuilder);
    }
}
