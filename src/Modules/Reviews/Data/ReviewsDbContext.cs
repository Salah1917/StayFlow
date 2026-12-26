using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Reviews.Domain;

namespace StayFlow.Modules.Reviews.Data;

public sealed class ReviewsDbContext : DbContext
{
    public const string SchemaName = "reviews";

    public ReviewsDbContext(DbContextOptions<ReviewsDbContext> options) : base(options)
    {
    }

    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ListingRatingAggregate> ListingAggregates => Set<ListingRatingAggregate>();
    public DbSet<ReviewReport> ReviewReports => Set<ReviewReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<Review>(entity =>
        {
            entity.ToTable("reviews");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.BookingId).HasColumnName("booking_id").IsRequired();
            entity.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
            entity.Property(x => x.ReviewerId).HasColumnName("reviewer_id").IsRequired();
            entity.Property(x => x.RevieweeId).HasColumnName("reviewee_id").IsRequired();
            entity.Property(x => x.Direction).HasConversion<string>().HasColumnName("direction").HasMaxLength(30).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasColumnName("status").HasMaxLength(20).IsRequired();
            entity.Property(x => x.OverallRating).HasColumnName("overall_rating").IsRequired();
            entity.Property(x => x.Cleanliness).HasColumnName("cleanliness");
            entity.Property(x => x.Accuracy).HasColumnName("accuracy");
            entity.Property(x => x.Communication).HasColumnName("communication");
            entity.Property(x => x.Location).HasColumnName("location");
            entity.Property(x => x.CheckIn).HasColumnName("check_in");
            entity.Property(x => x.Value).HasColumnName("value");
            entity.Property(x => x.Comment).HasColumnName("comment").HasMaxLength(Review.MaxCommentLength).IsRequired();
            entity.Property(x => x.PrivateFeedback).HasColumnName("private_feedback").HasMaxLength(Review.MaxCommentLength);
            entity.Property(x => x.HostResponse).HasColumnName("host_response").HasMaxLength(Review.MaxCommentLength);
            entity.Property(x => x.HostRespondedAt).HasColumnName("host_responded_at");
            entity.Property(x => x.CompletedAtUtc).HasColumnName("completed_at_utc").IsRequired();
            entity.Property(x => x.WindowClosesAtUtc).HasColumnName("window_closes_at_utc").IsRequired();
            entity.Property(x => x.SubmittedAt).HasColumnName("submitted_at").IsRequired();
            entity.Property(x => x.PublishedAt).HasColumnName("published_at");
            entity.Property(x => x.ModeratedAt).HasColumnName("moderated_at");
            entity.Property(x => x.ModeratedByAdminId).HasColumnName("moderated_by_admin_id");
            entity.Property(x => x.ModerationReason).HasColumnName("moderation_reason").HasMaxLength(500);

            entity.HasIndex(x => new { x.BookingId, x.ReviewerId })
                .IsUnique()
                .HasDatabaseName("ux_reviews_booking_reviewer");
            entity.HasIndex(x => new { x.ListingId, x.Status }).HasDatabaseName("ix_reviews_listing_status");
            entity.HasIndex(x => new { x.Status, x.WindowClosesAtUtc }).HasDatabaseName("ix_reviews_status_window");
        });

        modelBuilder.Entity<ListingRatingAggregate>(entity =>
        {
            entity.ToTable("listing_rating_aggregates");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("listing_id").ValueGeneratedNever();
            entity.Ignore(x => x.ListingId);
            entity.Property(x => x.ReviewCount).HasColumnName("review_count").IsRequired();
            entity.Property(x => x.AvgRating).HasColumnName("avg_rating").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.AvgCleanliness).HasColumnName("avg_cleanliness").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.AvgAccuracy).HasColumnName("avg_accuracy").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.AvgCommunication).HasColumnName("avg_communication").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.AvgLocation).HasColumnName("avg_location").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.AvgCheckIn).HasColumnName("avg_check_in").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.AvgValue).HasColumnName("avg_value").HasPrecision(4, 2).IsRequired();
            entity.Property(x => x.Stars1Count).HasColumnName("stars_1_count").IsRequired();
            entity.Property(x => x.Stars2Count).HasColumnName("stars_2_count").IsRequired();
            entity.Property(x => x.Stars3Count).HasColumnName("stars_3_count").IsRequired();
            entity.Property(x => x.Stars4Count).HasColumnName("stars_4_count").IsRequired();
            entity.Property(x => x.Stars5Count).HasColumnName("stars_5_count").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        });

        modelBuilder.Entity<ReviewReport>(entity =>
        {
            entity.ToTable("review_reports");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.ReviewId).HasColumnName("review_id").IsRequired();
            entity.Property(x => x.ReporterId).HasColumnName("reporter_id").IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(1000).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.HasIndex(x => x.ReviewId).HasDatabaseName("ix_review_reports_review_id");
        });

        base.OnModelCreating(modelBuilder);
    }
}
