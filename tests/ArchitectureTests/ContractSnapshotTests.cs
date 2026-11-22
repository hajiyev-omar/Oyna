using System.Reflection;
using System.Text;

namespace ArchitectureTests;

/// <summary>
/// Rule 4: a published contract is a snapshot. Every versioned event of every module is listed with its fields in
/// <c>Snapshots/contracts.txt</c>; any change to an existing record shows up here. Adding a nullable field in place is
/// allowed, a breaking change needs a V2 record, and either way the snapshot is updated on purpose, in the same commit.
/// </summary>
public sealed class ContractSnapshotTests
{
    private static string SnapshotPath =>
        Path.Combine(ModuleCatalog.SrcDirectory, "..", "tests", "ArchitectureTests", "Snapshots", "contracts.txt");

    [Fact]
    public void Versioned_contracts_match_the_snapshot()
    {
        var actual = Describe(ModuleCatalog.Discover().Select(m => m.Contracts));
        var expected = File.Exists(SnapshotPath) ? File.ReadAllText(SnapshotPath).ReplaceLineEndings("\n") : string.Empty;

        if (actual != expected)
        {
            File.WriteAllText(Path.ChangeExtension(SnapshotPath, ".received.txt"), actual);
        }

        Assert.True(actual == expected,
            "Contracts differ from Snapshots/contracts.txt. Compare with contracts.received.txt next to it; if the change "
            + "is intended and allowed by rule 4 (new nullable field or a new V2 record), copy it over the snapshot.");
    }

    private static string Describe(IEnumerable<Assembly> contracts)
    {
        var text = new StringBuilder();
        foreach (var type in contracts
                     .SelectMany(a => a.GetExportedTypes())
                     .Where(t => t.GetMethod("<Clone>$") is not null)
                     .OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            // The primary constructor: the one that is not the compiler's copy constructor.
            var constructor = type.GetConstructors()
                .Where(c => c.GetParameters() is not [{ } only] || only.ParameterType != type)
                .OrderByDescending(c => c.GetParameters().Length)
                .First();

            var nullability = new NullabilityInfoContext();
            var fields = constructor.GetParameters().Select(p => $"{Name(p.ParameterType, nullability.Create(p))} {p.Name}");
            text.Append(type.FullName).Append('(').AppendJoin(", ", fields).Append(")\n");
        }

        return text.ToString();
    }

    private static string Name(Type type, NullabilityInfo info)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            return inner.Name + "?";
        }

        if (type.IsGenericType)
        {
            var arguments = type.GetGenericArguments().Select((t, i) => Name(t, info.GenericTypeArguments[i]));
            return $"{type.Name[..type.Name.IndexOf('`')]}<{string.Join(", ", arguments)}>";
        }

        if (type.IsArray)
        {
            return Name(type.GetElementType()!, info.ElementType!) + "[]";
        }

        return type.Name + (info.ReadState == NullabilityState.Nullable ? "?" : string.Empty);
    }
}
