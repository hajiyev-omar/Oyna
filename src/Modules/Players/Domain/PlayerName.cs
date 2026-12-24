using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Players.Domain;

internal static partial class PlayerName
{
    public const int MinLength = 2;
    public const int MaxLength = 40;

    public static string Clean(string name) => Spaces().Replace(name.Normalize(NormalizationForm.FormC).Trim(), " ");

    /// <summary>Checks the cleaned name: letters first, then also spaces and <c>- ' .</c></summary>
    public static bool IsValid(string? name) =>
        name is not null && Clean(name) is { Length: >= MinLength and <= MaxLength } clean && Allowed().IsMatch(clean);

    /// <summary>
    /// Lower case without accents, so that "omer" finds "Ömər" and "ilqar" finds "İlqar". The database cannot do it:
    /// ə has no accent to drop, and the case of ı and i depends on the language.
    /// </summary>
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var c in Clean(text).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                folded.Append(c switch
                {
                    'ə' or 'Ə' => 'e',
                    'ı' => 'i',
                    _ => char.ToLowerInvariant(c),
                });
            }
        }

        return folded.ToString();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^\p{L}[\p{L}\p{M} .'’-]*\z")]
    private static partial Regex Allowed();
}

/// <summary>The districts of Baku, spelled as in the complexes of Fields.</summary>
internal static class Districts
{
    public static readonly IReadOnlyList<string> All =
    [
        "Binəqədi", "Nərimanov", "Nəsimi", "Nizami", "Pirallahı", "Qaradağ",
        "Sabunçu", "Səbail", "Suraxanı", "Xətai", "Xəzər", "Yasamal",
    ];
}
