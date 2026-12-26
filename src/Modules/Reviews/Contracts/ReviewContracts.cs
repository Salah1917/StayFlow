using System.Text.Json.Serialization;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Listings;

namespace StayFlow.Modules.Reviews.Contracts;

public sealed record ReviewRatingsDto(
    [property: JsonPropertyName("overall")] int Overall,
    [property: JsonPropertyName("cleanliness")] int? Cleanliness,
    [property: JsonPropertyName("accuracy")] int? Accuracy,
    [property: JsonPropertyName("communication")] int? Communication,
    [property: JsonPropertyName("location")] int? Location,
    [property: JsonPropertyName("check_in")] int? CheckIn,
    [property: JsonPropertyName("value")] int? Value);

public sealed record SubmitReviewRequest(
    [property: JsonPropertyName("ratings")] ReviewRatingsDto Ratings,
    [property: JsonPropertyName("comment")] string Comment,
    [property: JsonPropertyName("private_feedback")] string? PrivateFeedback);

public sealed record HostReviewResponseRequest(
    [property: JsonPropertyName("response")] string Response);

public sealed record ReportReviewRequest(
    [property: JsonPropertyName("reason")] string Reason);

public sealed record ModerateReviewStatusRequest(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("reason")] string? Reason);

public sealed record ReviewResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("booking_id")] Guid BookingId,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("reviewer_id")] Guid ReviewerId,
    [property: JsonPropertyName("reviewee_id")] Guid RevieweeId,
    [property: JsonPropertyName("direction")] string Direction,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("overall_rating")] int OverallRating,
    [property: JsonPropertyName("cleanliness")] int? Cleanliness,
    [property: JsonPropertyName("accuracy")] int? Accuracy,
    [property: JsonPropertyName("communication")] int? Communication,
    [property: JsonPropertyName("location")] int? Location,
    [property: JsonPropertyName("check_in")] int? CheckIn,
    [property: JsonPropertyName("value")] int? Value,
    [property: JsonPropertyName("comment")] string Comment,
    [property: JsonPropertyName("host_response")] string? HostResponse,
    [property: JsonPropertyName("host_responded_at")] DateTimeOffset? HostRespondedAt,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("submitted_at")] DateTimeOffset SubmittedAt);

public sealed record ListingReviewsPageResponse(
    [property: JsonPropertyName("summary")] ListingRatingSummary Summary,
    [property: JsonPropertyName("distribution")] IReadOnlyDictionary<int, int> Distribution,
    [property: JsonPropertyName("reviews")] PagedResult<ReviewResponse> Reviews);
