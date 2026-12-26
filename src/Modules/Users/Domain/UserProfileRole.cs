namespace StayFlow.Modules.Users.Domain;

public sealed class UserProfileRole
{
    private UserProfileRole()
    {
    }

    private UserProfileRole(Guid userId, string role)
    {
        UserId = userId;
        Role = role.Trim().ToLowerInvariant();
    }

    public Guid UserId { get; private set; }

    public string Role { get; private set; } = string.Empty;

    public UserProfile User { get; private set; } = null!;

    internal static UserProfileRole Create(Guid userId, string role) => new(userId, role);
}
