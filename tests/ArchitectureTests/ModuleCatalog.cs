using System.Reflection;
using System.Xml.Linq;

namespace ArchitectureTests;

/// <summary>A module is a pair of assemblies: <c>{Name}</c> and <c>{Name}.Contracts</c>.</summary>
public sealed record ModuleInfo(string Name, Assembly Implementation, Assembly Contracts, string ProjectFile, string ContractsProjectFile)
{
    public override string ToString() => Name;
}

internal static class ModuleCatalog
{
    private static readonly Lazy<string> RepoRoot = new(FindRepoRoot);

    public static string SrcDirectory => Path.Combine(RepoRoot.Value, "src");

    /// <summary>Modules found next to the test assembly. Add a project reference to a new module and it is picked up.</summary>
    public static IReadOnlyList<ModuleInfo> Discover()
    {
        var modules = new List<ModuleInfo>();
        foreach (var contractsDll in Directory.GetFiles(AppContext.BaseDirectory, "*.Contracts.dll"))
        {
            var contractsName = Path.GetFileNameWithoutExtension(contractsDll);
            var name = contractsName[..^".Contracts".Length];
            var implementationDll = Path.Combine(AppContext.BaseDirectory, name + ".dll");
            if (!File.Exists(implementationDll))
            {
                continue;
            }

            modules.Add(new ModuleInfo(
                name,
                Assembly.LoadFrom(implementationDll),
                Assembly.LoadFrom(contractsDll),
                Path.Combine(SrcDirectory, "Modules", name, name + ".csproj"),
                Path.Combine(SrcDirectory, "Modules", contractsName, contractsName + ".csproj")));
        }

        return modules.OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>Module names declared on disk, regardless of whether the test project references them.</summary>
    public static IReadOnlyList<string> NamesOnDisk() =>
        Directory.GetDirectories(Path.Combine(SrcDirectory, "Modules"))
            .Select(d => Path.GetFileName(d)!)
            .Where(n => !n.EndsWith(".Contracts", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    /// <summary>Every <c>*.Contracts</c> project on disk, including those of modules whose implementation does not exist yet.</summary>
    public static IReadOnlyList<string> ContractsOnDisk() =>
        Directory.GetDirectories(Path.Combine(SrcDirectory, "Modules"))
            .Select(d => Path.GetFileName(d)!)
            .Where(n => n.EndsWith(".Contracts", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    public static IEnumerable<object[]> AsTheoryData() => Discover().Select(m => new object[] { m });

    public static IReadOnlyList<string> ProjectReferences(string csprojPath) =>
        XDocument.Load(csprojPath).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(((string)e.Attribute("Include")!).Replace('\\', '/')))
            .ToList();

    public static IReadOnlyList<string> PackageReferences(string csprojPath) =>
        XDocument.Load(csprojPath).Descendants("PackageReference")
            .Select(e => (string)e.Attribute("Include")!)
            .ToList();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Oyna.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Oyna.slnx not found above the test output directory.");
    }
}
