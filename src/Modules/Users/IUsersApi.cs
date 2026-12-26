using StayFlow.Modules.Users.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Users;

/// <summary>
/// Public facade for the Users module.
/// </summary>
public interface IUsersApi
{
    Task<Result<UserProfileResponse>> GetMyProfileAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Result<UserProfileResponse>> UpdateMyProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<HostProfileDetailsResponse>> UpdateMyHostProfileAsync(
        Guid userId,
        UpdateHostProfileRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PayoutMethodResponse>> UpdateMyPayoutMethodAsync(
        Guid userId,
        UpdatePayoutMethodRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<VerificationResponse>> SubmitVerificationAsync(
        Guid userId,
        SubmitVerificationRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<VerificationResponse>> DecideVerificationAsync(
        Guid verificationId,
        DecideVerificationRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default);

    Task<Result<PublicHostProfileResponse>> GetHostAsync(Guid hostId, CancellationToken cancellationToken = default);

    Task<Result<PagedResult<AdminUserResponse>>> GetAdminUsersAsync(
        string? role,
        string? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminUserResponse>> UpdateUserStatusAsync(
        Guid userId,
        UpdateUserStatusRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default);

    Task<Result<UserProfileResponse>> GetUserProfileAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Result<PublicHostProfileResponse>> GetPublicHostAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> HasHostPayoutMethodAsync(Guid hostId, CancellationToken cancellationToken = default);

    Task<string?> GetHostPayoutMethodTokenAsync(Guid hostId, CancellationToken cancellationToken = default);
}
