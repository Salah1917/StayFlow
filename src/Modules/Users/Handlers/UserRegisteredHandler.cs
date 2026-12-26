using MediatR;
using StayFlow.Modules.Users.Data;
using StayFlow.Modules.Users.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Users.Handlers;

public sealed class UserRegisteredHandler(IUsersRepository repository, IClock clock)
    : INotificationHandler<UserRegistered>
{
    public async Task Handle(UserRegistered notification, CancellationToken cancellationToken)
    {
        var existing = await repository.FindProfileAsync(notification.UserId, includeRoles: false, cancellationToken);
        if (existing is not null)
        {
            return;
        }

        IReadOnlyList<string> roles = UserRoles.IsValid(notification.RequestedRole) &&
            !notification.RequestedRole.Equals(UserRoles.Admin, StringComparison.OrdinalIgnoreCase) &&
            !notification.RequestedRole.Equals(UserRoles.Host, StringComparison.OrdinalIgnoreCase)
            ? [notification.RequestedRole.Trim().ToLowerInvariant()]
            : [UserRoles.Guest];

        var profile = UserProfile.Register(
            notification.UserId,
            notification.Email,
            notification.FullName,
            roles,
            clock.UtcNow);

        await repository.AddAsync(profile, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
    }
}
