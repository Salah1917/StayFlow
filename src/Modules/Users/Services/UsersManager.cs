using MediatR;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Users.Contracts;
using StayFlow.Modules.Users.Data;
using StayFlow.Modules.Users.Domain;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Users.Services;

public sealed class UsersManager(
    IUsersRepository repository,
    UserMeCache meCache,
    HostProfileCache hostCache,
    IUserAccountManager accounts,
    IHostListingsProvider hostListingsProvider,
    IHostResponseStatsProvider hostResponseStatsProvider,
    IPublisher publisher,
    IClock clock,
    ILogger<UsersManager> logger) : IUsersApi
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public async Task<Result<UserProfileResponse>> GetMyProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (meCache.TryGet(userId, out var cached))
        {
            return Result<UserProfileResponse>.Success(cached);
        }

        var loaded = await LoadProfileAsync(userId, cancellationToken);
        if (loaded.IsSuccess)
        {
            meCache.Set(userId, loaded.Value);
        }

        return loaded;
    }

    public async Task<Result<UserProfileResponse>> UpdateMyProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Email is not null)
        {
            return Fail<UserProfileResponse>(
                "email_not_updateable",
                "Email cannot be changed through this endpoint.",
                ErrorType.Validation);
        }

        var profile = await repository.FindProfileAsync(userId, includeRoles: true, cancellationToken);
        if (profile is null)
        {
            return Fail<UserProfileResponse>("profile_not_found", "Profile not found.", ErrorType.NotFound);
        }

        try
        {
            profile.UpdateProfile(
                request.FullName,
                request.Phone,
                request.AvatarUrl,
                request.Bio,
                clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Fail<UserProfileResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await repository.SaveChangesAsync(cancellationToken);

        InvalidateUserCaches(userId);
        var hostProfile = profile.HasRole(UserRoles.Host)
            ? await repository.FindHostProfileAsync(userId, cancellationToken)
            : null;

        logger.LogInformation("Profile updated for user {UserId}", userId);
        return Result<UserProfileResponse>.Success(MapProfile(profile, hostProfile));
    }

    public async Task<Result<HostProfileDetailsResponse>> UpdateMyHostProfileAsync(
        Guid userId,
        UpdateHostProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.FindProfileAsync(userId, includeRoles: true, cancellationToken);
        if (profile is null)
        {
            return Fail<HostProfileDetailsResponse>("profile_not_found", "Profile not found.", ErrorType.NotFound);
        }

        if (!profile.HasRole(UserRoles.Host))
        {
            return Fail<HostProfileDetailsResponse>("host_role_required", "Only hosts can update host profiles.", ErrorType.Forbidden);
        }

        var hostProfile = await repository.FindHostProfileAsync(userId, cancellationToken);
        var isNew = hostProfile is null;
        hostProfile ??= HostProfile.Create(userId, clock.UtcNow);

        try
        {
            hostProfile.Update(
                request.About,
                request.Languages,
                request.ResponseTimeHint,
                request.Work,
                request.Location,
                clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Fail<HostProfileDetailsResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (isNew)
        {
            await repository.AddAsync(hostProfile, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);
        InvalidateUserCaches(userId);

        logger.LogInformation("Host profile updated for user {UserId}", userId);
        return Result<HostProfileDetailsResponse>.Success(MapHostDetails(hostProfile));
    }

    public async Task<Result<PayoutMethodResponse>> UpdateMyPayoutMethodAsync(
        Guid userId,
        UpdatePayoutMethodRequest request,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.FindProfileAsync(userId, includeRoles: true, cancellationToken);
        if (profile is null)
        {
            return Fail<PayoutMethodResponse>("profile_not_found", "Profile not found.", ErrorType.NotFound);
        }

        if (!profile.HasRole(UserRoles.Host))
        {
            return Fail<PayoutMethodResponse>("host_role_required", "Only hosts can configure a payout method.", ErrorType.Forbidden);
        }

        var hostProfile = await repository.FindHostProfileAsync(userId, cancellationToken);
        var isNew = hostProfile is null;
        hostProfile ??= HostProfile.Create(userId, clock.UtcNow);

        try
        {
            hostProfile.SetPayoutMethod(request.Token, request.MaskedLabel, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Fail<PayoutMethodResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (isNew)
        {
            await repository.AddAsync(hostProfile, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);
        InvalidateUserCaches(userId);

        logger.LogInformation("Payout method updated for host {HostId}", userId);
        return Result<PayoutMethodResponse>.Success(new PayoutMethodResponse(
            hostProfile.HasPayoutMethod,
            hostProfile.PayoutMethodLabel,
            hostProfile.PayoutMethodUpdatedAt));
    }

    public async Task<Result<VerificationResponse>> SubmitVerificationAsync(
        Guid userId,
        SubmitVerificationRequest request,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.FindProfileAsync(userId, includeRoles: false, cancellationToken);
        if (profile is null)
        {
            return Fail<VerificationResponse>("profile_not_found", "Profile not found.", ErrorType.NotFound);
        }

        VerificationRequest verification;
        try
        {
            verification = VerificationRequest.Submit(
                userId,
                request.DocumentType,
                request.ReferenceCode,
                clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Fail<VerificationResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await repository.AddAsync(verification, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Verification request {VerificationId} submitted by user {UserId} ({DocumentType})",
            verification.Id,
            userId,
            verification.DocumentType);

        return Result<VerificationResponse>.Success(MapVerification(verification));
    }

    public async Task<Result<VerificationResponse>> DecideVerificationAsync(
        Guid verificationId,
        DecideVerificationRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        var verification = await repository.FindVerificationRequestAsync(verificationId, cancellationToken);
        if (verification is null)
        {
            return Fail<VerificationResponse>("verification_not_found", "Verification request not found.", ErrorType.NotFound);
        }

        var profile = await repository.FindProfileAsync(verification.UserId, includeRoles: false, cancellationToken);
        if (profile is null)
        {
            return Fail<VerificationResponse>("profile_not_found", "User profile not found.", ErrorType.NotFound);
        }

        var now = clock.UtcNow;
        try
        {
            if (request.Approve)
            {
                verification.Approve(adminUserId, now);
                profile.MarkVerified(now);
            }
            else
            {
                verification.Reject(adminUserId, request.Reason ?? string.Empty, now);
            }
        }
        catch (DomainException ex)
        {
            var errorType = verification.Status != VerificationStatus.Pending
                ? ErrorType.Conflict
                : ErrorType.Validation;
            return Fail<VerificationResponse>("verification_decision_invalid", ex.Message, errorType);
        }

        var audit = UserAuditLogEntry.RecordVerificationDecision(
            adminUserId,
            verification.UserId,
            profile.Status,
            request.Approve ? "Verification approved" : $"Verification rejected: {request.Reason}",
            now);

        await repository.AddAsync(audit, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        InvalidateUserCaches(verification.UserId);

        if (request.Approve)
        {
            await publisher.Publish(
                new UserVerificationApproved(verification.UserId, verification.Id, now),
                cancellationToken);
        }

        logger.LogInformation(
            "Admin {AdminUserId} {Decision} verification {VerificationId} for user {UserId}",
            adminUserId,
            request.Approve ? "approved" : "rejected",
            verification.Id,
            verification.UserId);

        return Result<VerificationResponse>.Success(MapVerification(verification));
    }

    public async Task<Result<PublicHostProfileResponse>> GetHostAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        if (hostCache.TryGet(hostId, out var cached))
        {
            return Result<PublicHostProfileResponse>.Success(cached);
        }

        var profile = await repository.FindProfileAsync(hostId, includeRoles: true, cancellationToken);
        if (profile is null ||
            !profile.HasRole(UserRoles.Host) ||
            profile.Status != AccountStatus.Active)
        {
            return Fail<PublicHostProfileResponse>("host_not_found", "Host not found.", ErrorType.NotFound);
        }

        var hostProfile = await repository.FindHostProfileAsync(hostId, cancellationToken);
        var listings = await hostListingsProvider.GetHostListingsAsync(hostId, cancellationToken);
        var responseRate = await hostResponseStatsProvider.GetResponseRateAsync(hostId, cancellationToken);

        var response = new PublicHostProfileResponse(
            profile.Id,
            profile.FirstName,
            profile.AvatarUrl,
            hostProfile?.About,
            hostProfile?.Languages ?? [],
            profile.CreatedAt,
            listings.ListingCount,
            listings.ReviewCount,
            listings.AvgRating,
            responseRate,
            hostProfile?.ResponseTimeHint,
            profile.IsVerified,
            listings.PublishedListings);

        hostCache.Set(hostId, response);
        return Result<PublicHostProfileResponse>.Success(response);
    }

    public Task<Result<PagedResult<AdminUserResponse>>> GetAdminUsersAsync(
        string? role,
        string? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (role is not null && !UserRoles.IsValid(role))
        {
            return Task.FromResult(Fail<PagedResult<AdminUserResponse>>(
                "invalid_role",
                $"Role must be one of: {string.Join(", ", UserRoles.All)}.",
                ErrorType.Validation));
        }

        AccountStatus? parsedStatus = null;
        if (status is not null)
        {
            if (!Enum.TryParse<AccountStatus>(status, ignoreCase: true, out var statusValue))
            {
                return Task.FromResult(Fail<PagedResult<AdminUserResponse>>(
                    "invalid_status",
                    $"Status must be one of: {string.Join(", ", Enum.GetNames<AccountStatus>())}.",
                    ErrorType.Validation));
            }
            parsedStatus = statusValue;
        }

        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

        return QueryUsersAsync(role, parsedStatus, search, page, pageSize, cancellationToken);
    }

    private async Task<Result<PagedResult<AdminUserResponse>>> QueryUsersAsync(
        string? role,
        AccountStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var (profiles, total) = await repository.QueryUsersAsync(role, status, search, page, pageSize, cancellationToken);
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);

        return Result<PagedResult<AdminUserResponse>>.Success(new PagedResult<AdminUserResponse>(
            profiles.Select(MapAdmin).ToArray(),
            page,
            pageSize,
            total,
            totalPages));
    }

    public async Task<Result<AdminUserResponse>> UpdateUserStatusAsync(
        Guid userId,
        UpdateUserStatusRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<AccountStatus>(request.Status, ignoreCase: true, out var newStatus))
        {
            return Fail<AdminUserResponse>(
                "invalid_status",
                $"Status must be one of: {string.Join(", ", Enum.GetNames<AccountStatus>())}.",
                ErrorType.Validation);
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (reason is { Length: > UserAuditLogEntry.MaxReasonLength })
        {
            return Fail<AdminUserResponse>(
                "reason_too_long",
                $"Reason cannot exceed {UserAuditLogEntry.MaxReasonLength} characters.",
                ErrorType.Validation);
        }

        var profile = await repository.FindProfileAsync(userId, includeRoles: true, cancellationToken);
        if (profile is null)
        {
            return Fail<AdminUserResponse>("user_not_found", "User not found.", ErrorType.NotFound);
        }

        if (profile.Status == newStatus)
        {
            return Result<AdminUserResponse>.Success(MapAdmin(profile));
        }

        var account = await accounts.SetStatusAsync(userId, newStatus, reason, cancellationToken);
        if (!account.IsSuccess)
        {
            return Fail<AdminUserResponse>(account.Error!.Code, account.Error.Description, account.Error.Type);
        }

        var now = clock.UtcNow;
        var previous = profile.Status;
        profile.ChangeStatus(newStatus, now);

        var audit = UserAuditLogEntry.RecordStatusChange(adminUserId, userId, previous, newStatus, reason, now);
        await repository.AddAsync(audit, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        InvalidateUserCaches(userId);

        await publisher.Publish(
            new UserStatusChanged(userId, previous, newStatus, reason, adminUserId, now),
            cancellationToken);

        logger.LogInformation(
            "Admin {AdminUserId} changed user {UserId} status from {PreviousStatus} to {NewStatus}",
            adminUserId,
            userId,
            previous,
            newStatus);

        return Result<AdminUserResponse>.Success(MapAdmin(profile));
    }

    public Task<Result<UserProfileResponse>> GetUserProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        LoadProfileAsync(userId, cancellationToken);

    public Task<Result<PublicHostProfileResponse>> GetPublicHostAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        GetHostAsync(userId, cancellationToken);

    public async Task<bool> HasHostPayoutMethodAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var hostProfile = await repository.FindHostProfileAsync(hostId, cancellationToken);
        return hostProfile?.HasPayoutMethod == true;
    }

    public async Task<string?> GetHostPayoutMethodTokenAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var hostProfile = await repository.FindHostProfileAsync(hostId, cancellationToken);
        return hostProfile?.PayoutMethodToken;
    }

    private async Task<Result<UserProfileResponse>> LoadProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await repository.FindProfileAsync(userId, includeRoles: true, cancellationToken);
        if (profile is null)
        {
            return Fail<UserProfileResponse>("profile_not_found", "Profile not found.", ErrorType.NotFound);
        }

        var hostProfile = profile.HasRole(UserRoles.Host)
            ? await repository.FindHostProfileAsync(userId, cancellationToken)
            : null;

        return Result<UserProfileResponse>.Success(MapProfile(profile, hostProfile));
    }

    private void InvalidateUserCaches(Guid userId)
    {
        meCache.Remove(userId);
        hostCache.Remove(userId);
    }

    private static UserProfileResponse MapProfile(UserProfile profile, HostProfile? hostProfile) => new(
        profile.Id,
        profile.Email,
        profile.FullName,
        profile.GetRoleNames().ToList(),
        profile.AvatarUrl,
        profile.Phone,
        profile.Bio,
        profile.IsVerified,
        hostProfile is null ? null : MapHostDetails(hostProfile),
        profile.CreatedAt);

    private static HostProfileDetailsResponse MapHostDetails(HostProfile hostProfile) => new(
        hostProfile.About,
        hostProfile.Languages,
        hostProfile.ResponseTimeHint,
        hostProfile.Work,
        hostProfile.Location,
        hostProfile.HasPayoutMethod,
        hostProfile.PayoutMethodLabel);

    private static VerificationResponse MapVerification(VerificationRequest verification) => new(
        verification.Id,
        verification.UserId,
        verification.DocumentType,
        verification.Status.ToString().ToLowerInvariant(),
        verification.RejectionReason,
        verification.CreatedAt,
        verification.ReviewedAt);

    private static AdminUserResponse MapAdmin(UserProfile profile) => new(
        profile.Id,
        profile.Email,
        profile.FullName,
        profile.GetRoleNames().ToList(),
        profile.Status.ToString().ToLowerInvariant(),
        profile.IsVerified,
        profile.CreatedAt,
        profile.UpdatedAt);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
