using System.Text.RegularExpressions;

namespace Identity.Domain;

/// <summary>Azerbaijani numbers in E.164: <c>+994</c> and 9 digits. The only accepted form, nothing is normalised.</summary>
internal static partial class Phone
{
    public const string Pattern = @"^\+994[0-9]{9}$";

    public static bool IsValid(string? phone) => phone is not null && Regex().IsMatch(phone);

    /// <summary>For logs: <c>+99450***4567</c>.</summary>
    public static string Mask(string phone) =>
        phone.Length > 9 ? string.Concat(phone.AsSpan(0, 6), "***", phone.AsSpan(phone.Length - 4)) : "***";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex Regex();
}
