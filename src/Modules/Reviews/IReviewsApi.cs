using StayFlow.Modules.Reviews.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Reviews;

public interface IReviewsApi
{
    Task<Result<ReviewResponse>> SubmitReviewAsync(
        Guid bookingId,
        Guid reviewerId,
        SubmitReviewRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ListingReviewsPageResponse>> GetListingReviewsAsync(
        Guid listingId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<ReviewResponse>>> GetHostReviewsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<ReviewResponse>> AddHostResponseAsync(
        Guid reviewId,
        Guid hostId,
        HostReviewResponseRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> ReportReviewAsync(
        Guid reviewId,
        Guid reporterId,
        ReportReviewRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ReviewResponse>> ModerateReviewAsync(
        Guid reviewId,
        Guid adminUserId,
        ModerateReviewStatusRequest request,
        CancellationToken cancellationToken = default);
}
