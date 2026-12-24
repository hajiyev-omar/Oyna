using System.Text.RegularExpressions;

namespace Companies.Domain;

/// <summary>
/// What the applicant fills in on H-01, saved as it is (jsonb). Everything may be empty until the application is
/// submitted; what is present has passed <c>SaveCompanyApplication.Validator</c>.
/// </summary>
internal sealed record CompanyForm(
    string? CompanyName = null,
    string? Voen = null,
    string? EmailDomain = null,
    string? ContactName = null,
    string? ContactPhone = null,
    string? ContactEmail = null)
{
    public CompanyForm Cleaned() => new(
        Clean(CompanyName),
        Clean(Voen),
        Clean(Clean(EmailDomain)?.TrimStart('@'))?.ToLowerInvariant(),   // one spelling: the domain is unique
        Clean(ContactName),
        Clean(ContactPhone),
        Clean(ContactEmail));

    /// <summary>Names of the empty parts, as in docs/api/companies.yaml.</summary>
    public IEnumerable<string> Missing()
    {
        (string Name, string? Value)[] parts =
        [
            ("companyName", CompanyName),
            ("voen", Voen),
            ("emailDomain", EmailDomain),
            ("contactName", ContactName),
            ("contactPhone", ContactPhone),
            ("contactEmail", ContactEmail),
        ];
        return parts.Where(p => p.Value is null).Select(p => p.Name);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

internal static partial class EmailDomain
{
    public const int MaxLength = 253;

    /// <summary>Anyone can have an address there, so such a domain says nothing about an employer.</summary>
    private static readonly HashSet<string> PublicMail =
    [
        "gmail.com", "googlemail.com", "outlook.com", "hotmail.com", "live.com", "msn.com", "yahoo.com", "icloud.com",
        "me.com", "aol.com", "proton.me", "protonmail.com", "gmx.com", "mail.ru", "bk.ru", "inbox.ru", "list.ru",
        "internet.ru", "yandex.ru", "yandex.com", "ya.ru", "rambler.ru", "mail.az", "box.az",
    ];

    public static bool IsValid(string domain) => domain.Length <= MaxLength && Regex().IsMatch(domain);

    public static bool IsPublicMail(string domain) => PublicMail.Contains(domain);

    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]([a-z0-9-]{0,61}[a-z0-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex Regex();
}
