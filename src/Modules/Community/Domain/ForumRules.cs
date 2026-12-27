using System.Globalization;
using System.Text;
using Common.Text;

namespace Community.Domain;

internal static class ForumRules
{
    public const int MinTitle = 5;
    public const int MaxTitle = 100;
    public const int MaxText = 2000;
    public const int MinComment = 3;
    public const int MaxComment = 300;
    public const int QuoteLength = 100;

    public const int TopicsPerDay = 5;
    public const int RepliesPerDay = 50;
    public const int ComplaintsPerDay = 20;

    /// <summary>In a section, hidden ones too.</summary>
    public const int MaxPinned = 3;

    /// <summary>On M-38.</summary>
    public const int MaxPopular = 5;

    /// <summary>Replies and likes that count for a popular topic.</summary>
    public static readonly TimeSpan PopularWindow = TimeSpan.FromDays(14);

    /// <summary>One line.</summary>
    public static string CleanTitle(string? title) => NameText.Clean(title ?? string.Empty);

    /// <summary>Everything stays as typed, also what looks like HTML. Only the line breaks become the same and the spaces around go.</summary>
    public static string CleanText(string? text) =>
        (text ?? string.Empty).ReplaceLineEndings("\n").Normalize(NormalizationForm.FormC).Trim();

    /// <summary>The length as a person counts it: an emoji is one character, not two.</summary>
    public static bool IsText(string text, int min, int max)
    {
        var length = 0;
        var isVisible = false;
        foreach (var rune in text.EnumerateRunes())
        {
            length++;
            var category = Rune.GetUnicodeCategory(rune);
            if (category == UnicodeCategory.Control && rune.Value is not ('\n' or '\t'))
            {
                return false;   // PostgreSQL refuses a zero character
            }

            isVisible |= !Rune.IsWhiteSpace(rune) && category is not (UnicodeCategory.Control or UnicodeCategory.Format);
        }

        return isVisible && length >= min && length <= max;
    }

    public static string Quote(string text) => string.Concat(text.EnumerateRunes().Take(QuoteLength));
}
