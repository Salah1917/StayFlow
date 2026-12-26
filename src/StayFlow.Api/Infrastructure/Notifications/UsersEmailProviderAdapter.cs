using StayFlow.Modules.Notifications.Services;
using StayFlow.Modules.Users;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Api.Infrastructure.Notifications;

/// <summary>
/// Host-level adapter bridging Notifications' <see cref="IUserEmailProvider"/> seam
/// to Users' public <see cref="IUsersApi"/> facade.
/// </summary>
public sealed class UsersEmailProviderAdapter(IUsersApi users) : IUserEmailProvider
{
    public async Task<Result<string>> GetEmailAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var profile = await users.GetUserProfileAsync(userId, cancellationToken);
        return profile.IsSuccess
            ? Result<string>.Success(profile.Value.Email)
            : Result<string>.Failure(profile.Error!);
    }
}
