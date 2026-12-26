using StayFlow.Modules.Analytics.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Analytics;

public interface IAnalyticsApi
{
    Task<Result<HostAnalyticsOverviewResponse>> GetHostOverviewAsync(
        Guid hostId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    Task<Result<HostListingAnalyticsResponse>> GetListingAnalyticsAsync(
        Guid hostId,
        Guid listingId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    Task<Result<AdminPlatformAnalyticsResponse>> GetAdminAnalyticsAsync(
        CancellationToken cancellationToken = default);
}
