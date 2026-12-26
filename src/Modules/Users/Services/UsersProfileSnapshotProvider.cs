using StayFlow.Modules.Users.Data;
using StayFlow.SharedKernel.Accounts;

namespace StayFlow.Modules.Users.Services;

public sealed class UsersProfileSnapshotProvider(IUsersRepository repository) : IUserProfileSnapshotProvider
{
    public async Task<UserProfileSnapshot?> GetProfileSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var profile = await repository.FindProfileAsync(userId, includeRoles: false, cancellationToken);
        return profile is null
            ? null
            : new UserProfileSnapshot(profile.Id, profile.FullName, profile.Phone, profile.AvatarUrl);
    }
}
