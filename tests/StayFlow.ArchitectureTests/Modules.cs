using System.Reflection;

namespace StayFlow.ArchitectureTests;

internal static class Modules
{
    public static readonly string[] PlannedNames =
    [
        "Auth",
        "Users",
        "Listings",
        "Media",
        "Booking",
        "Payments",
        "Search",
        "Reviews",
        "Messaging",
        "Notifications",
        "Analytics"
    ];

    public static string AssemblyName(string module) => $"StayFlow.Modules.{module}";

    public static Assembly? TryLoad(string module)
    {
        try
        {
            return Assembly.Load(AssemblyName(module));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public static IReadOnlyList<(string Name, Assembly Assembly)> PresentModules() =>
        PlannedNames
            .Select(name => (Name: name, Assembly: TryLoad(name)))
            .Where(item => item.Assembly is not null)
            .Select(item => (item.Name, item.Assembly!))
            .ToArray();

    public static string[] ForbiddenFor(string module) =>
        PlannedNames
            .Where(name => name != module)
            .Select(AssemblyName)
            .Append("StayFlow.Api")
            .ToArray();
}
