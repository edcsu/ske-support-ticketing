using System.Reflection;
using SupportDesk.SharedKernel;

namespace SupportDesk.Architecture.Tests;

public class ModuleTests
{
    private static readonly Assembly[] Modules = [.. typeof(Program).Assembly.GetReferencedAssemblies()
        .Where(x => x.Name!.StartsWith("SupportDesk.")).Select(Assembly.Load).Where(x => x.GetTypes().Any(t => typeof(IModule).IsAssignableFrom(t) && t.IsClass))];

    [Fact]
    public void All_ten_modules_are_checked() => Modules.Length.ShouldBe(10);

    [Fact]
    public void Modules_only_use_each_others_contracts()
    {
        var names = Modules.Select(x => x.GetName().Name).ToHashSet();
        var broken = from module in Modules
                     from used in module.GetReferencedAssemblies()
                     where names.Contains(used.Name)
                     select $"{module.GetName().Name} uses {used.Name}";
        broken.ShouldBeEmpty();
    }

    [Fact]
    public void A_module_shows_one_public_class()
    {
        foreach (var module in Modules)
            module.GetExportedTypes()
                .Where(x => !x.Namespace!.EndsWith(".Migrations") && !typeof(IModule).IsAssignableFrom(x))
                .Select(x => x.FullName).ShouldBeEmpty(module.GetName().Name);
    }

    [Fact]
    public void Mediatr_stays_on_the_version_with_the_free_licence() =>
        typeof(MediatR.Mediator).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.ShouldStartWith("12.5.0");
}
