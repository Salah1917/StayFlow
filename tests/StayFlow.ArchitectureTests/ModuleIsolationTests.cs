using NetArchTest.Rules;

namespace StayFlow.ArchitectureTests;

public sealed class ModuleIsolationTests
{
    [Fact]
    public void Present_modules_do_not_reference_other_modules_or_the_api()
    {
        foreach (var (module, assembly) in Modules.PresentModules())
        {
            var forbidden = Modules.ForbiddenFor(module);
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(forbidden)
                .GetResult();

            Assert.True(
                result.IsSuccessful,
                result.IsSuccessful
                    ? null
                    : $"{module}: {string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>())}");
        }
    }

    [Fact]
    public void Shared_kernel_does_not_reference_modules_or_the_api()
    {
        var forbidden = Modules.PlannedNames
            .Select(Modules.AssemblyName)
            .Append("StayFlow.Api")
            .ToArray();

        var result = Types.InAssembly(typeof(StayFlow.SharedKernel.Domain.Entity<>).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(
            result.IsSuccessful,
            result.IsSuccessful
                ? null
                : string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>()));
    }
}
