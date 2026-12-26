using MediatR;
using StayFlow.Modules.Users.Data;
using StayFlow.Modules.Users.Domain;
using StayFlow.Modules.Users.Services;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Users.Handlers;

public sealed class HostActivatedHandler(
    IUsersRepository repository,
    UserMeCache meCache,
    HostProfileCache hostCache,
    IClock clock) : INotificationHandler<HostActivated>
{
    public async Task Handle(HostActivated notification, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var profile = await repository.FindProfileAsync(notification.UserId, includeRoles: true, cancellationToken);
        if (profile is null)
        {
            profile = UserProfile.Register(
                notification.UserId,
                notification.Email,
                notification.FullName,
                [UserRoles.Guest, UserRoles.Host],
                now);
            await repository.AddAsync(profile, cancellationToken);
        }
        else
        {
            profile.AddRole(UserRoles.Guest);
            profile.AddRole(UserRoles.Host);

            if (!string.Equals(profile.FullName, notification.FullName, StringComparison.Ordinal))
            {
                profile.UpdateProfile(notification.FullName, phone: null, avatarUrl: null, bio: null, now);
            }
        }

        if (await repository.FindHostProfileAsync(notification.UserId, cancellationToken) is null)
        {
            await repository.AddAsync(HostProfile.Create(notification.UserId, now), cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);
        meCache.Remove(notification.UserId);
        hostCache.Remove(notification.UserId);
    }
}
