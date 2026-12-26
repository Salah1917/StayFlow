using StayFlow.SharedKernel.Accounts;
using StayFlow.Modules.Users.Data;
using StayFlow.SharedKernel.Payments;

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

public sealed class UsersHostPayoutMethodReader(IUsersRepository repository) : IHostPayoutMethodReader
{
    public async Task<string?> GetPayoutMethodTokenAsync(Guid hostId, CancellationToken cancellationToken = default)
    {
        var hostProfile = await repository.FindHostProfileAsync(hostId, cancellationToken);
        return hostProfile?.PayoutMethodToken;
    }
}
