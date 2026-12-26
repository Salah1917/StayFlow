using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Reviews.Contracts;
using StayFlow.Modules.Reviews.Data;
using StayFlow.Modules.Reviews.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Reviews;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Reviews.Services;

public sealed class ReviewsManager(
    ReviewsDbContext db,
    IBookingReviewSeam bookingSeam,
    IPublisher publisher,
    IClock clock,
    ILogger<ReviewsManager> logger) : IReviewsApi
{
    public async Task<Result<ReviewResponse>> SubmitReviewAsync(
        Guid bookingId,
        Guid reviewerId,
        SubmitReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request?.Ratings is null)
        {
            return Fail<ReviewResponse>("ratings_required", "Ratings are required.", ErrorType.Validation);
        }

        var booking = await bookingSeam.GetForReviewAsync(bookingId, cancellationToken);
        if (booking is null)
        {
            return Fail<ReviewResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        var isGuest = booking.GuestId == reviewerId;
        var isHost = booking.HostId == reviewerId;
        if (!isGuest && !isHost)
        {
            return Fail<ReviewResponse>("booking_participant_only", "Only booking participants can review this booking.", ErrorType.Forbidden);
        }

        if (!booking.IsCompleted)
        {
            return Fail<ReviewResponse>("booking_not_completed", "Reviews can only be submitted after the booking is completed.", ErrorType.Forbidden);
        }

        var now = clock.UtcNow;
        if (now > booking.CompletedAtUtc.AddDays(Review.ReviewWindowDays))
        {
            return Fail<ReviewResponse>("review_window_closed", "The 14-day review submission window has closed.", ErrorType.Validation);
        }

        var alreadyReviewed = await db.Reviews.AnyAsync(
            r => r.BookingId == bookingId && r.ReviewerId == reviewerId,
            cancellationToken);
        if (alreadyReviewed)
        {
            return Fail<ReviewResponse>("already_reviewed", "You have already reviewed this booking.", ErrorType.Conflict);
        }

        Review review;
        try
        {
            if (isGuest)
            {
                if (!request.Ratings.Cleanliness.HasValue || !request.Ratings.Accuracy.HasValue
                    || !request.Ratings.Communication.HasValue || !request.Ratings.Location.HasValue
                    || !request.Ratings.CheckIn.HasValue || !request.Ratings.Value.HasValue)
                {
                    return Fail<ReviewResponse>(
                        "category_ratings_required",
                        "All category ratings (cleanliness, accuracy, communication, location, check_in, value) are required for guest reviews.",
                        ErrorType.Validation);
                }

                review = Review.SubmitGuestReview(
                    booking.BookingId,
                    booking.ListingId,
                    booking.GuestId,
                    booking.HostId,
                    request.Ratings.Overall,
                    request.Ratings.Cleanliness.Value,
                    request.Ratings.Accuracy.Value,
                    request.Ratings.Communication.Value,
                    request.Ratings.Location.Value,
                    request.Ratings.CheckIn.Value,
                    request.Ratings.Value.Value,
                    request.Comment,
                    request.PrivateFeedback,
                    booking.CompletedAtUtc,
                    now);
            }
            else
            {
                review = Review.SubmitHostReview(
                    booking.BookingId,
                    booking.ListingId,
                    booking.HostId,
                    booking.GuestId,
                    request.Ratings.Overall,
                    request.Comment,
                    booking.CompletedAtUtc,
                    now);
            }
        }
        catch (DomainException ex)
        {
            return Fail<ReviewResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await db.Reviews.AddAsync(review, cancellationToken);

        // Double-blind: check if the other participant has already submitted
        var otherSubmitted = await db.Reviews
            .FirstOrDefaultAsync(r => r.BookingId == bookingId && r.ReviewerId != reviewerId && r.Status == ReviewStatus.Submitted, cancellationToken);

        var publishedNow = new List<Review>();
        if (otherSubmitted is not null)
        {
            review.Publish(now);
            otherSubmitted.Publish(now);
            publishedNow.Add(review);
            publishedNow.Add(otherSubmitted);

            foreach (var pub in publishedNow.Where(r => r.Direction == ReviewDirection.GuestToListing))
            {
                await ApplyIncrementalAggregateAsync(pub, now, cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var pub in publishedNow)
        {
            await publisher.Publish(
                new ReviewPublished(pub.Id, pub.BookingId, pub.ListingId, pub.ReviewerId, pub.RevieweeId, pub.OverallRating, now),
                cancellationToken);
        }

        logger.LogInformation(
            "Review {ReviewId} submitted by {ReviewerId} for booking {BookingId} (status={Status})",
            review.Id,
            reviewerId,
            bookingId,
            review.Status);

        return Result<ReviewResponse>.Success(MapReview(review));
    }

    public async Task<int> PublishExpiredDoubleBlindReviewsAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var due = await db.Reviews
            .Where(r => r.Status == ReviewStatus.Submitted && r.WindowClosesAtUtc <= now)
            .OrderBy(r => r.WindowClosesAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);

        if (due.Count == 0)
        {
            return 0;
        }

        foreach (var review in due)
        {
            review.Publish(now);
            if (review.Direction == ReviewDirection.GuestToListing)
            {
                await ApplyIncrementalAggregateAsync(review, now, cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var review in due)
        {
            await publisher.Publish(
                new ReviewPublished(review.Id, review.BookingId, review.ListingId, review.ReviewerId, review.RevieweeId, review.OverallRating, now),
                cancellationToken);
        }

        logger.LogInformation("Auto-published {Count} single-sided reviews whose 14-day window elapsed", due.Count);
        return due.Count;
    }

    public async Task<Result<ListingReviewsPageResponse>> GetListingReviewsAsync(
        Guid listingId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var query = db.Reviews
            .AsNoTracking()
            .Where(r => r.ListingId == listingId
                && r.Direction == ReviewDirection.GuestToListing
                && r.Status == ReviewStatus.Published);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.PublishedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var agg = await db.ListingAggregates.AsNoTracking().FirstOrDefaultAsync(a => a.Id == listingId, cancellationToken);
        var summary = agg is null
            ? new ListingRatingSummary(0m, 0, 0m, 0m, 0m, 0m, 0m, 0m)
            : new ListingRatingSummary(
                agg.AvgRating, agg.ReviewCount, agg.AvgCleanliness, agg.AvgAccuracy,
                agg.AvgCommunication, agg.AvgLocation, agg.AvgCheckIn, agg.AvgValue);

        var distribution = new Dictionary<int, int>
        {
            [5] = agg?.Stars5Count ?? 0,
            [4] = agg?.Stars4Count ?? 0,
            [3] = agg?.Stars3Count ?? 0,
            [2] = agg?.Stars2Count ?? 0,
            [1] = agg?.Stars1Count ?? 0
        };

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        var paged = new PagedResult<ReviewResponse>(items.Select(MapReview).ToArray(), page, pageSize, total, totalPages);

        return Result<ListingReviewsPageResponse>.Success(new ListingReviewsPageResponse(summary, distribution, paged));
    }

    public async Task<Result<PagedResult<ReviewResponse>>> GetHostReviewsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var query = db.Reviews
            .AsNoTracking()
            .Where(r => r.RevieweeId == hostId && r.Status == ReviewStatus.Published);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.PublishedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return Result<PagedResult<ReviewResponse>>.Success(
            new PagedResult<ReviewResponse>(items.Select(MapReview).ToArray(), page, pageSize, total, totalPages));
    }

    public async Task<Result<ReviewResponse>> AddHostResponseAsync(
        Guid reviewId,
        Guid hostId,
        HostReviewResponseRequest request,
        CancellationToken cancellationToken = default)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId, cancellationToken);
        if (review is null)
        {
            return Fail<ReviewResponse>("review_not_found", "Review not found.", ErrorType.NotFound);
        }

        if (review.RevieweeId != hostId || review.Direction != ReviewDirection.GuestToListing)
        {
            return Fail<ReviewResponse>("listing_host_only", "Only the listing host can respond to this review.", ErrorType.Forbidden);
        }

        try
        {
            review.AddHostResponse(request?.Response ?? string.Empty, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            var type = !string.IsNullOrWhiteSpace(review.HostResponse) || review.Status != ReviewStatus.Published
                ? ErrorType.Conflict
                : ErrorType.Validation;
            return Fail<ReviewResponse>("host_response_invalid", ex.Message, type);
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Host {HostId} added response to review {ReviewId} for listing {ListingId}",
            hostId,
            review.Id,
            review.ListingId);
        return Result<ReviewResponse>.Success(MapReview(review));
    }

    public async Task<Result> ReportReviewAsync(
        Guid reviewId,
        Guid reporterId,
        ReportReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        var exists = await db.Reviews.AnyAsync(r => r.Id == reviewId, cancellationToken);
        if (!exists)
        {
            return Result.Failure(new Error("review_not_found", "Review not found.", ErrorType.NotFound));
        }

        ReviewReport report;
        try
        {
            report = ReviewReport.Create(reviewId, reporterId, request?.Reason ?? string.Empty, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Result.Failure(new Error("validation_failed", ex.Message, ErrorType.Validation));
        }

        await db.ReviewReports.AddAsync(report, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogWarning("User {ReporterId} reported review {ReviewId} (reportId={ReportId})", reporterId, reviewId, report.Id);
        return Result.Success();
    }

    public async Task<Result<ReviewResponse>> ModerateReviewAsync(
        Guid reviewId,
        Guid adminUserId,
        ModerateReviewStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var statusArg = (request?.Status ?? string.Empty).Trim().ToLowerInvariant();
        if (statusArg is not ("hidden" or "published" or "hide" or "restore"))
        {
            return Fail<ReviewResponse>("invalid_status", "Status must be 'hidden' or 'published'.", ErrorType.Validation);
        }

        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId, cancellationToken);
        if (review is null)
        {
            return Fail<ReviewResponse>("review_not_found", "Review not found.", ErrorType.NotFound);
        }

        var now = clock.UtcNow;
        var hide = statusArg is "hidden" or "hide";
        review.SetModerationStatus(hide, adminUserId, request?.Reason, now);
        await db.SaveChangesAsync(cancellationToken);

        if (review.Direction == ReviewDirection.GuestToListing)
        {
            await RecomputeAggregateAsync(review.ListingId, now, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await publisher.Publish(
                new ReviewPublished(review.Id, review.BookingId, review.ListingId, review.ReviewerId, review.RevieweeId, review.OverallRating, now),
                cancellationToken);
        }

        logger.LogInformation(
            "Admin {AdminUserId} moderated review {ReviewId} to {Status} (reason: {Reason})",
            adminUserId,
            reviewId,
            review.Status,
            request?.Reason);

        return Result<ReviewResponse>.Success(MapReview(review));
    }

    private async Task ApplyIncrementalAggregateAsync(
        Review review,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var agg = await db.ListingAggregates.FirstOrDefaultAsync(a => a.Id == review.ListingId, cancellationToken);
        if (agg is null)
        {
            agg = ListingRatingAggregate.Create(review.ListingId, now);
            await db.ListingAggregates.AddAsync(agg, cancellationToken);
        }

        agg.ApplyPublishedReview(review, now);
    }

    private async Task RecomputeAggregateAsync(
        Guid listingId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var published = await db.Reviews
            .Where(r => r.ListingId == listingId
                && r.Direction == ReviewDirection.GuestToListing
                && r.Status == ReviewStatus.Published)
            .ToListAsync(cancellationToken);

        var agg = await db.ListingAggregates.FirstOrDefaultAsync(a => a.Id == listingId, cancellationToken);
        if (agg is null)
        {
            agg = ListingRatingAggregate.Create(listingId, now);
            await db.ListingAggregates.AddAsync(agg, cancellationToken);
        }

        agg.RecomputeFrom(published, now);
    }

    private static ReviewResponse MapReview(Review r) => new(
        r.Id,
        r.BookingId,
        r.ListingId,
        r.ReviewerId,
        r.RevieweeId,
        r.Direction == ReviewDirection.GuestToListing ? "guest_to_listing" : "host_to_guest",
        r.Status.ToString().ToLowerInvariant(),
        r.OverallRating,
        r.Cleanliness,
        r.Accuracy,
        r.Communication,
        r.Location,
        r.CheckIn,
        r.Value,
        r.Comment,
        r.HostResponse,
        r.HostRespondedAt,
        r.PublishedAt,
        r.SubmittedAt);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}

public sealed class ReviewsLifecycleJobs(
    ReviewsManager reviewsManager,
    ILogger<ReviewsLifecycleJobs> logger)
{
    public async Task PublishExpiredReviewsAsync(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting Hangfire job reviews-publish-expired");
        try
        {
            var count = await reviewsManager.PublishExpiredDoubleBlindReviewsAsync(cancellationToken);
            logger.LogInformation("Completed Hangfire job reviews-publish-expired (published={PublishedCount})", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Hangfire job reviews-publish-expired failed");
            throw;
        }
    }
}
