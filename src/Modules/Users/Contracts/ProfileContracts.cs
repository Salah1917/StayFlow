using System.Text.Json.Serialization;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Users.Contracts;

public sealed record HostProfileDetailsResponse(
    [property: JsonPropertyName("about")] string? About,
    [property: JsonPropertyName("languages")] IReadOnlyList<string> Languages,
    [property: JsonPropertyName("response_time_hint")] string? ResponseTimeHint,
    [property: JsonPropertyName("work")] string? Work,
    [property: JsonPropertyName("location")] string? Location,
    [property: JsonPropertyName("has_payout_method")] bool HasPayoutMethod,
    [property: JsonPropertyName("payout_method_label")] string? PayoutMethodLabel);

public sealed record UserProfileResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles,
    [property: JsonPropertyName("avatar_url")] string? AvatarUrl,
    [property: JsonPropertyName("phone")] string? Phone,
    [property: JsonPropertyName("bio")] string? Bio,
    [property: JsonPropertyName("is_verified")] bool IsVerified,
    [property: JsonPropertyName("host_profile")] HostProfileDetailsResponse? HostProfile,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed class UpdateProfileRequest
{
    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("full_name")]
    public string? FullName { get; set; }

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    [JsonPropertyName("bio")]
    public string? Bio { get; set; }
}

public sealed class UpdateHostProfileRequest
{
    [JsonPropertyName("about")]
    public string? About { get; set; }

    [JsonPropertyName("languages")]
    public List<string>? Languages { get; set; }

    [JsonPropertyName("response_time_hint")]
    public string? ResponseTimeHint { get; set; }

    [JsonPropertyName("work")]
    public string? Work { get; set; }

    [JsonPropertyName("location")]
    public string? Location { get; set; }
}

public sealed record UpdatePayoutMethodRequest(
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("masked_label")] string MaskedLabel);

public sealed record PayoutMethodResponse(
    [property: JsonPropertyName("has_payout_method")] bool HasPayoutMethod,
    [property: JsonPropertyName("masked_label")] string? MaskedLabel,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt);

public sealed record SubmitVerificationRequest(
    [property: JsonPropertyName("document_type")] string DocumentType,
    [property: JsonPropertyName("reference_code")] string ReferenceCode);

public sealed record DecideVerificationRequest(
    [property: JsonPropertyName("approve")] bool Approve,
    [property: JsonPropertyName("reason")] string? Reason);

public sealed record VerificationResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("user_id")] Guid UserId,
    [property: JsonPropertyName("document_type")] string DocumentType,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("rejection_reason")] string? RejectionReason,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("reviewed_at")] DateTimeOffset? ReviewedAt);

public sealed record PublicHostProfileResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("first_name")] string FirstName,
    [property: JsonPropertyName("avatar_url")] string? AvatarUrl,
    [property: JsonPropertyName("about")] string? About,
    [property: JsonPropertyName("languages")] IReadOnlyList<string> Languages,
    [property: JsonPropertyName("joined_at")] DateTimeOffset JoinedAt,
    [property: JsonPropertyName("listing_count")] int ListingCount,
    [property: JsonPropertyName("review_count")] int ReviewCount,
    [property: JsonPropertyName("avg_rating")] decimal AvgRating,
    [property: JsonPropertyName("response_rate")] decimal? ResponseRate,
    [property: JsonPropertyName("response_time_hint")] string? ResponseTimeHint,
    [property: JsonPropertyName("is_verified")] bool IsVerified,
    [property: JsonPropertyName("listings")] IReadOnlyList<HostPublicListingSummary> Listings);
