using System.Text.RegularExpressions;

namespace Identity.Domain;

/// <summary>Azerbaijani numbers in E.164: <c>+994</c> and 9 digits. The only accepted form, nothing is normalised.</summary>
internal static partial class Phone
{
    public const string Pattern = @"^\+994[0-9]{9}$";

    private const string TestPrefix = "+99450000";

    public static bool IsValid(string? phone) => phone is not null && Regex().IsMatch(phone);

    /// <summary>The project's fake numbers, <c>+99450000xxxx</c>.</summary>
    public static bool IsTest(string phone) => IsValid(phone) && phone.StartsWith(TestPrefix, StringComparison.Ordinal);

    /// <summary>For logs: <c>+99450***4567</c>.</summary>
    public static string Mask(string phone) =>
        phone.Length > 9 ? string.Concat(phone.AsSpan(0, 6), "***", phone.AsSpan(phone.Length - 4)) : "***";

    /// <summary>For the admin and the owner panel: <c>+994 55 ••• •• 07</c>.</summary>
    public static string MaskForAdmin(string phone) => $"{phone[..4]} {phone[4..6]} ••• •• {phone[^2..]}";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex Regex();
}
