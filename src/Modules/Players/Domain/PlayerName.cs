using System.Text.RegularExpressions;
using Common.Text;

namespace Players.Domain;

internal static partial class PlayerName
{
    public const int MinLength = 2;
    public const int MaxLength = 40;

    /// <summary>Checks the cleaned name: letters first, then also spaces and <c>- ' .</c></summary>
    public static bool IsValid(string? name) =>
        name is not null && NameText.Clean(name) is { Length: >= MinLength and <= MaxLength } clean && Allowed().IsMatch(clean);

    [GeneratedRegex(@"^\p{L}[\p{L}\p{M} .'’-]*\z")]
    private static partial Regex Allowed();
}
