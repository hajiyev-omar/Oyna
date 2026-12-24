using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Common.Text;

/// <summary>Names of players and teams: how they are saved and how they are compared.</summary>
public static partial class NameText
{
    public static string Clean(string name) => Spaces().Replace(name.Normalize(NormalizationForm.FormC).Trim(), " ");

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
}
