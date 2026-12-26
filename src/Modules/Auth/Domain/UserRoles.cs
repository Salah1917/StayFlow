namespace StayFlow.Modules.Auth.Domain;

/// <summary>
/// StayFlow account roles. Roles are additive: a user starts as <see cref="Guest"/>
/// and can activate <see cref="Host"/> while retaining guest capabilities.
/// </summary>
public static class UserRoles
{
    public const string Guest = "guest";
    public const string Host = "host";
    public const string Admin = "admin";

    public static bool IsValid(string role) =>
        role is Guest or Host or Admin;

    public static IReadOnlyList<string> All { get; } = [Guest, Host, Admin];
}
