using System.Reflection;
using System.Runtime.Versioning;

namespace StayFlow.ArchitectureTests;

public sealed class PublicApiSeamTests
{
    [Fact]
    public void Implemented_modules_are_present_and_expose_public_api_facades()
    {
        var expectedPresent = new[] { "Auth", "Users", "Media", "Notifications", "Listings", "Booking", "Payments" };
        var presentNames = Modules.PresentModules().Select(m => m.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var expected in expectedPresent)
        {
            Assert.Contains(expected, presentNames);
        }
    }

    [Fact]
    public void Present_modules_expose_a_public_api_facade()
    {
        foreach (var (module, assembly) in Modules.PresentModules())
        {
            var interfaceName = $"I{module}Api";
            var type = assembly.GetTypes().FirstOrDefault(
                candidate => candidate.Name == interfaceName && candidate.IsInterface);

            Assert.NotNull(type);
            Assert.True(type!.IsPublic);
        }
    }

    [Fact]
    public void Core_assemblies_and_present_modules_target_net10()
    {
        var coreAssemblies = new[]
        {
            typeof(StayFlow.SharedKernel.Domain.Entity<>).Assembly,
            typeof(Program).Assembly
        };

        foreach (var assembly in coreAssemblies.Concat(Modules.PresentModules().Select(m => m.Assembly)))
        {
            var framework = assembly
                .GetCustomAttributes<TargetFrameworkAttribute>()
                .Single()
                .FrameworkName;

            Assert.Equal(".NETCoreApp,Version=v10.0", framework);
        }
    }
}
