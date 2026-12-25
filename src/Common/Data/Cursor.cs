using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Common.Data;

/// <summary>An opaque position in a list: the sort values of the last row.</summary>
public static class Cursor
{
    private const char Separator = '\n';

    public static string Encode(IFormattable first, Guid id) => Encode(first.ToString(null, CultureInfo.InvariantCulture), id);

    public static string Encode(string first, Guid id) =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes($"{first}{Separator}{id}"));

    public static string Encode(DateTimeOffset first, Guid id) => Encode(first.ToString("O", CultureInfo.InvariantCulture), id);

    public static bool TryDecodeTime(string cursor, out DateTimeOffset first, out Guid id)
    {
        first = default;
        if (!TryDecode(cursor, out var text, out id)
            || !DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        first = parsed.ToUniversalTime();
        return true;
    }

    public static bool TryDecode(string cursor, out string first, out Guid id)
    {
        (first, id) = (string.Empty, Guid.Empty);
        try
        {
            var parts = new UTF8Encoding(false, throwOnInvalidBytes: true)
                .GetString(WebEncoders.Base64UrlDecode(cursor)).Split(Separator);
            first = parts[0];
            // PostgreSQL refuses a zero character in a text.
            return parts.Length == 2 && !first.Contains('\0') && Guid.TryParse(parts[1], out id);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return false;
        }
    }
}
