namespace StayFlow.Modules.Users.Domain;

public static class UserRoles
{
    public const string Guest = "guest";
    public const string Host = "host";
    public const string Admin = "admin";

    public static bool IsValid(string role) =>
        role.Equals(Guest, StringComparison.OrdinalIgnoreCase) ||
        role.Equals(Host, StringComparison.OrdinalIgnoreCase) ||
        role.Equals(Admin, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> All { get; } = [Guest, Host, Admin];
}
