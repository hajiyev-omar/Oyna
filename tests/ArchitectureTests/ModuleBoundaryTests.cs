using System.Reflection;
using System.Text.RegularExpressions;

namespace ArchitectureTests;

/// <summary>Golden rules 1 and 4 from CLAUDE.md, checked without Docker.</summary>
public sealed partial class ModuleBoundaryTests
{
    private static readonly string[] CoreProjects = ["SharedKernel", "Common"];

    public static IEnumerable<object[]> Modules => ModuleCatalog.AsTheoryData();

    [Fact]
    public void Every_module_on_disk_is_covered_by_these_tests()
    {
        var covered = ModuleCatalog.Discover().Select(m => m.Name).ToHashSet();

        var missing = ModuleCatalog.NamesOnDisk().Where(n => !covered.Contains(n)).ToList();

        Assert.True(missing.Count == 0,
            $"Modules not referenced by ArchitectureTests.csproj (add both {{Module}} and {{Module}}.Contracts): {string.Join(", ", missing)}");
    }

    // ---- Rule 1: a module references only SharedKernel, Common and other modules' *.Contracts ----

    [Theory, MemberData(nameof(Modules))]
    public void Module_project_references_only_core_and_foreign_contracts(ModuleInfo module)
    {
        var contracts = ModuleCatalog.ContractsOnDisk();

        var violations = ModuleCatalog.ProjectReferences(module.ProjectFile)
            .Where(reference => !CoreProjects.Contains(reference))
            .Where(reference => !contracts.Contains(reference))
            .ToList();

        Assert.True(violations.Count == 0,
            $"{module.Name} references {string.Join(", ", violations)}. Allowed: SharedKernel, Common, other modules' *.Contracts.");
    }

    [Theory, MemberData(nameof(Modules))]
    public void Module_assembly_does_not_load_another_modules_implementation(ModuleInfo module)
    {
        var others = ModuleCatalog.NamesOnDisk().Where(n => n != module.Name).ToHashSet();

        var violations = module.Implementation.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(others.Contains)
            .ToList();

        Assert.True(violations.Count == 0,
            $"{module.Name} compiles against implementation of {string.Join(", ", violations)}. Use that module's *.Contracts.");
    }

    [Theory, MemberData(nameof(Modules))]
    public void Module_exposes_only_its_module_class(ModuleInfo module)
    {
        var entryPoint = $"{module.Name}.{module.Name}Module";

        var publicTypes = module.Implementation.GetTypes()
            .Where(IsPubliclyVisible)
            .Where(t => !IsGeneratedMigration(t))
            .Where(t => !IsTimerMessage(t, entryPoint))
            .Select(t => t.FullName!)
            .ToList();

        Assert.Equal([entryPoint], publicTypes);
    }

    [Theory, MemberData(nameof(Modules))]
    public void Module_class_is_static_and_declares_its_schema(ModuleInfo module)
    {
        var type = module.Implementation.GetType($"{module.Name}.{module.Name}Module");
        Assert.NotNull(type);
        Assert.True(type.IsAbstract && type.IsSealed, $"{type.Name} must be a static class.");

        var schema = type.GetField("Schema", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(schema);
        Assert.Equal(module.Name.ToLowerInvariant(), (string?)schema.GetRawConstantValue());
    }

    // ---- Contracts: no dependencies, only snapshots (rule 4) ----

    [Fact]
    public void Every_contracts_project_on_disk_has_no_project_or_package_references()
    {
        // Covers Contracts of modules whose implementation does not exist yet (e.g. Fields.Contracts).
        foreach (var name in ModuleCatalog.ContractsOnDisk())
        {
            var csproj = Path.Combine(ModuleCatalog.SrcDirectory, "Modules", name, name + ".csproj");

            Assert.True(ModuleCatalog.ProjectReferences(csproj).Count == 0, $"{name} must not reference projects.");
            Assert.True(ModuleCatalog.PackageReferences(csproj).Count == 0, $"{name} must not reference packages.");
        }
    }

    [Theory, MemberData(nameof(Modules))]
    public void Contracts_have_no_project_or_package_references(ModuleInfo module)
    {
        Assert.Empty(ModuleCatalog.ProjectReferences(module.ContractsProjectFile));
        Assert.Empty(ModuleCatalog.PackageReferences(module.ContractsProjectFile));
    }

    [Theory, MemberData(nameof(Modules))]
    public void Contracts_reference_only_system_assemblies(ModuleInfo module)
    {
        var violations = module.Contracts.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n != "System" && !n.StartsWith("System.", StringComparison.Ordinal) && n != "netstandard")
            .ToList();

        Assert.True(violations.Count == 0, $"{module.Name}.Contracts references {string.Join(", ", violations)}.");
    }

    [Theory, MemberData(nameof(Modules))]
    public void Versioned_events_are_records_with_event_id_occurred_at_and_version(ModuleInfo module)
    {
        var events = module.Contracts.GetExportedTypes().Where(t => VersionedName().IsMatch(t.Name)).ToList();

        var problems = new List<string>();
        foreach (var type in events)
        {
            if (type.GetMethod("<Clone>$") is null)
            {
                problems.Add($"{type.Name} must be a record");
            }

            foreach (var required in new[] { "EventId", "OccurredAt", "Version" })
            {
                if (type.GetProperty(required) is null)
                {
                    problems.Add($"{type.Name} lacks {required}");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    [Theory, MemberData(nameof(Modules))]
    public void Facade_interfaces_are_named_after_the_module(ModuleInfo module)
    {
        var interfaces = module.Contracts.GetExportedTypes().Where(t => t.IsInterface).ToList();

        var wrong = interfaces.Where(t => t.Name != $"I{module.Name}Queries").Select(t => t.Name).ToList();

        Assert.True(wrong.Count == 0,
            $"Interfaces in {module.Name}.Contracts must be the read-only facade I{module.Name}Queries, found: {string.Join(", ", wrong)}.");
    }

    // ---- Shared building blocks ----

    [Fact]
    public void SharedKernel_has_no_dependencies()
    {
        var csproj = Path.Combine(ModuleCatalog.SrcDirectory, "SharedKernel", "SharedKernel.csproj");

        Assert.Empty(ModuleCatalog.ProjectReferences(csproj));
        Assert.Empty(ModuleCatalog.PackageReferences(csproj));
    }

    [Fact]
    public void Common_depends_only_on_SharedKernel()
    {
        var csproj = Path.Combine(ModuleCatalog.SrcDirectory, "Common", "Common.csproj");

        Assert.Equal(["SharedKernel"], ModuleCatalog.ProjectReferences(csproj));
    }

    [Fact]
    public void Core_projects_do_not_depend_on_any_module()
    {
        var modules = ModuleCatalog.NamesOnDisk()
            .SelectMany(n => new[] { n, n + ".Contracts" })
            .ToHashSet();

        foreach (var project in CoreProjects)
        {
            var csproj = Path.Combine(ModuleCatalog.SrcDirectory, project, project + ".csproj");
            var violations = ModuleCatalog.ProjectReferences(csproj).Where(modules.Contains).ToList();

            Assert.True(violations.Count == 0, $"{project} references modules: {string.Join(", ", violations)}.");
        }
    }

    private static bool IsPubliclyVisible(Type type) =>
        type.IsPublic || (type.IsNestedPublic && type.DeclaringType is { } outer && IsPubliclyVisible(outer));

    /// <summary>Variant A of step 4: Wolverine accepts only public messages, so timers nest in the module class.</summary>
    private static bool IsTimerMessage(Type type, string entryPoint) =>
        type.IsNested && type.DeclaringType!.FullName == entryPoint && type.IsSealed && type.GetMethod("<Clone>$") is not null;

    private static bool IsGeneratedMigration(Type type) =>
        type.Namespace?.EndsWith(".Data.Migrations", StringComparison.Ordinal) == true;

    [GeneratedRegex(@"V\d+$")]
    private static partial Regex VersionedName();
}
