using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Reviews.Domain;

public enum ReviewDirection
{
    GuestToListing,
    HostToGuest
}

public enum ReviewStatus
{
    Submitted,
    Published,
    Hidden
}

public sealed class Review : Entity<Guid>
{
    public const int MaxCommentLength = 2000;
    public const int ReviewWindowDays = 14;

    private Review()
    {
        Comment = string.Empty;
    }

    private Review(
        Guid id,
        Guid bookingId,
        Guid listingId,
        Guid reviewerId,
        Guid revieweeId,
        ReviewDirection direction,
        int overallRating,
        int? cleanliness,
        int? accuracy,
        int? communication,
        int? location,
        int? checkIn,
        int? value,
        string comment,
        string? privateFeedback,
        DateTimeOffset completedAtUtc,
        DateTimeOffset now)
        : base(id)
    {
        BookingId = bookingId;
        ListingId = listingId;
        ReviewerId = reviewerId;
        RevieweeId = revieweeId;
        Direction = direction;
        Status = ReviewStatus.Submitted;
        OverallRating = overallRating;
        Cleanliness = cleanliness;
        Accuracy = accuracy;
        Communication = communication;
        Location = location;
        CheckIn = checkIn;
        Value = value;
        Comment = comment;
        PrivateFeedback = privateFeedback;
        CompletedAtUtc = completedAtUtc;
        WindowClosesAtUtc = completedAtUtc.AddDays(ReviewWindowDays);
        SubmittedAt = now;
    }

    public Guid BookingId { get; private set; }
    public Guid ListingId { get; private set; }
    public Guid ReviewerId { get; private set; }
    public Guid RevieweeId { get; private set; }
    public ReviewDirection Direction { get; private set; }
    public ReviewStatus Status { get; private set; }
    public int OverallRating { get; private set; }
    public int? Cleanliness { get; private set; }
    public int? Accuracy { get; private set; }
    public int? Communication { get; private set; }
    public int? Location { get; private set; }
    public int? CheckIn { get; private set; }
    public int? Value { get; private set; }
    public string Comment { get; private set; }
    public string? PrivateFeedback { get; private set; }
    public string? HostResponse { get; private set; }
    public DateTimeOffset? HostRespondedAt { get; private set; }
    public DateTimeOffset CompletedAtUtc { get; private set; }
    public DateTimeOffset WindowClosesAtUtc { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? ModeratedAt { get; private set; }
    public Guid? ModeratedByAdminId { get; private set; }
    public string? ModerationReason { get; private set; }

    public static Review SubmitGuestReview(
        Guid bookingId,
        Guid listingId,
        Guid guestId,
        Guid hostId,
        int overall,
        int cleanliness,
        int accuracy,
        int communication,
        int location,
        int checkIn,
        int value,
        string comment,
        string? privateFeedback,
        DateTimeOffset completedAtUtc,
        DateTimeOffset now)
    {
        ValidateRating(overall, "overall");
        ValidateRating(cleanliness, "cleanliness");
        ValidateRating(accuracy, "accuracy");
        ValidateRating(communication, "communication");
        ValidateRating(location, "location");
        ValidateRating(checkIn, "check_in");
        ValidateRating(value, "value");

        var normalizedComment = ValidateComment(comment);
        var normalizedPrivate = NormalizeOptionalText(privateFeedback, "private_feedback");

        return new Review(
            Guid.NewGuid(),
            bookingId,
            listingId,
            guestId,
            hostId,
            ReviewDirection.GuestToListing,
            overall,
            cleanliness,
            accuracy,
            communication,
            location,
            checkIn,
            value,
            normalizedComment,
            normalizedPrivate,
            completedAtUtc,
            now);
    }

    public static Review SubmitHostReview(
        Guid bookingId,
        Guid listingId,
        Guid hostId,
        Guid guestId,
        int overall,
        string comment,
        DateTimeOffset completedAtUtc,
        DateTimeOffset now)
    {
        ValidateRating(overall, "overall");
        var normalizedComment = ValidateComment(comment);

        return new Review(
            Guid.NewGuid(),
            bookingId,
            listingId,
            hostId,
            guestId,
            ReviewDirection.HostToGuest,
            overall,
            null, null, null, null, null, null,
            normalizedComment,
            null,
            completedAtUtc,
            now);
    }

    public void Publish(DateTimeOffset now)
    {
        if (Status == ReviewStatus.Submitted)
        {
            Status = ReviewStatus.Published;
            PublishedAt = now;
        }
    }

    public void AddHostResponse(string response, DateTimeOffset now)
    {
        if (Direction != ReviewDirection.GuestToListing)
        {
            throw new DomainException("Hosts can only respond to guest reviews of their listing.");
        }
        if (Status != ReviewStatus.Published)
        {
            throw new DomainException("Can only respond to a published review.");
        }
        if (!string.IsNullOrWhiteSpace(HostResponse))
        {
            throw new DomainException("Host has already responded to this review.");
        }

        HostResponse = ValidateComment(response);
        HostRespondedAt = now;
    }

    public void SetModerationStatus(bool hide, Guid adminUserId, string? reason, DateTimeOffset now)
    {
        Status = hide ? ReviewStatus.Hidden : ReviewStatus.Published;
        ModeratedByAdminId = adminUserId;
        ModerationReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        ModeratedAt = now;
        if (!hide && !PublishedAt.HasValue)
        {
            PublishedAt = now;
        }
    }

    private static void ValidateRating(int rating, string name)
    {
        if (rating is < 1 or > 5)
        {
            throw new DomainException($"Rating '{name}' must be between 1 and 5.");
        }
    }

    private static string ValidateComment(string? comment)
    {
        var trimmed = (comment ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxCommentLength)
        {
            throw new DomainException($"Comment must be between 1 and {MaxCommentLength} characters.");
        }
        return trimmed;
    }

    private static string? NormalizeOptionalText(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        var trimmed = value.Trim();
        if (trimmed.Length > MaxCommentLength)
        {
            throw new DomainException($"{field} cannot exceed {MaxCommentLength} characters.");
        }
        return trimmed;
    }
}

public sealed class ListingRatingAggregate : Entity<Guid>
{
    private ListingRatingAggregate()
    {
    }

    private ListingRatingAggregate(Guid listingId, DateTimeOffset now)
        : base(listingId)
    {
        UpdatedAt = now;
    }

    public Guid ListingId => Id;
    public int ReviewCount { get; private set; }
    public decimal AvgRating { get; private set; }
    public decimal AvgCleanliness { get; private set; }
    public decimal AvgAccuracy { get; private set; }
    public decimal AvgCommunication { get; private set; }
    public decimal AvgLocation { get; private set; }
    public decimal AvgCheckIn { get; private set; }
    public decimal AvgValue { get; private set; }
    public int Stars1Count { get; private set; }
    public int Stars2Count { get; private set; }
    public int Stars3Count { get; private set; }
    public int Stars4Count { get; private set; }
    public int Stars5Count { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ListingRatingAggregate Create(Guid listingId, DateTimeOffset now) => new(listingId, now);

    public void ApplyPublishedReview(Review review, DateTimeOffset now)
    {
        if (review.Direction != ReviewDirection.GuestToListing)
        {
            return;
        }

        var prevCount = ReviewCount;
        var nextCount = prevCount + 1;

        AvgRating = IncrementalAvg(AvgRating, prevCount, review.OverallRating);
        AvgCleanliness = IncrementalAvg(AvgCleanliness, prevCount, review.Cleanliness ?? review.OverallRating);
        AvgAccuracy = IncrementalAvg(AvgAccuracy, prevCount, review.Accuracy ?? review.OverallRating);
        AvgCommunication = IncrementalAvg(AvgCommunication, prevCount, review.Communication ?? review.OverallRating);
        AvgLocation = IncrementalAvg(AvgLocation, prevCount, review.Location ?? review.OverallRating);
        AvgCheckIn = IncrementalAvg(AvgCheckIn, prevCount, review.CheckIn ?? review.OverallRating);
        AvgValue = IncrementalAvg(AvgValue, prevCount, review.Value ?? review.OverallRating);
        ReviewCount = nextCount;

        switch (review.OverallRating)
        {
            case 1: Stars1Count++; break;
            case 2: Stars2Count++; break;
            case 3: Stars3Count++; break;
            case 4: Stars4Count++; break;
            case 5: Stars5Count++; break;
        }

        UpdatedAt = now;
    }

    public void RecomputeFrom(IReadOnlyList<Review> publishedGuestReviews, DateTimeOffset now)
    {
        ReviewCount = publishedGuestReviews.Count;
        if (ReviewCount == 0)
        {
            AvgRating = AvgCleanliness = AvgAccuracy = AvgCommunication = AvgLocation = AvgCheckIn = AvgValue = 0m;
            Stars1Count = Stars2Count = Stars3Count = Stars4Count = Stars5Count = 0;
            UpdatedAt = now;
            return;
        }

        AvgRating = Math.Round((decimal)publishedGuestReviews.Average(r => r.OverallRating), 2);
        AvgCleanliness = Math.Round((decimal)publishedGuestReviews.Average(r => r.Cleanliness ?? r.OverallRating), 2);
        AvgAccuracy = Math.Round((decimal)publishedGuestReviews.Average(r => r.Accuracy ?? r.OverallRating), 2);
        AvgCommunication = Math.Round((decimal)publishedGuestReviews.Average(r => r.Communication ?? r.OverallRating), 2);
        AvgLocation = Math.Round((decimal)publishedGuestReviews.Average(r => r.Location ?? r.OverallRating), 2);
        AvgCheckIn = Math.Round((decimal)publishedGuestReviews.Average(r => r.CheckIn ?? r.OverallRating), 2);
        AvgValue = Math.Round((decimal)publishedGuestReviews.Average(r => r.Value ?? r.OverallRating), 2);
        Stars1Count = publishedGuestReviews.Count(r => r.OverallRating == 1);
        Stars2Count = publishedGuestReviews.Count(r => r.OverallRating == 2);
        Stars3Count = publishedGuestReviews.Count(r => r.OverallRating == 3);
        Stars4Count = publishedGuestReviews.Count(r => r.OverallRating == 4);
        Stars5Count = publishedGuestReviews.Count(r => r.OverallRating == 5);
        UpdatedAt = now;
    }

    private static decimal IncrementalAvg(decimal currentAvg, int currentCount, int newValue) =>
        Math.Round(((currentAvg * currentCount) + newValue) / (currentCount + 1), 2);
}

public sealed class ReviewReport : Entity<Guid>
{
    private ReviewReport()
    {
        Reason = string.Empty;
    }

    private ReviewReport(Guid id, Guid reviewId, Guid reporterId, string reason, DateTimeOffset now)
        : base(id)
    {
        ReviewId = reviewId;
        ReporterId = reporterId;
        Reason = reason;
        CreatedAt = now;
    }

    public Guid ReviewId { get; private set; }
    public Guid ReporterId { get; private set; }
    public string Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ReviewReport Create(Guid reviewId, Guid reporterId, string reason, DateTimeOffset now)
    {
        var trimmed = (reason ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > 1000)
        {
            throw new DomainException("Report reason must be between 1 and 1000 characters.");
        }

        return new ReviewReport(Guid.NewGuid(), reviewId, reporterId, trimmed, now);
    }
}
