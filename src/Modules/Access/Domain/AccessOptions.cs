using Microsoft.Extensions.Options;

namespace Access.Domain;

/// <summary>Section <c>Access</c>. <see cref="TicketKeys"/> are secrets (public repo): user-secrets or environment variables only.</summary>
internal sealed class AccessOptions
{
    public const string SectionName = "Access";
    public const int MinKeyBytes = 32;

    /// <summary>
    /// Key id → base64. New tickets use the highest id. Add a new key to change it, and remove the old one when the last
    /// match with its tickets is over.
    /// </summary>
    public Dictionary<int, string> TicketKeys { get; set; } = [];

    /// <summary>From the end of a match to the no-show check: the time for phones that were without internet.</summary>
    public TimeSpan NoShowDelay { get; set; } = TimeSpan.FromHours(6);
}

internal sealed class AccessOptionsValidator : IValidateOptions<AccessOptions>
{
    public ValidateOptionsResult Validate(string? name, AccessOptions options)
    {
        if (options.TicketKeys.Count == 0)
        {
            return ValidateOptionsResult.Fail(
                "Access:TicketKeys has no key. " +
                "Set it with: dotnet user-secrets set \"Access:TicketKeys:1\" \"$(openssl rand -base64 32)\" --project src/Api");
        }

        var failures = options.TicketKeys
            .Where(k => k.Key is < 1 or > short.MaxValue || !IsLongEnough(k.Value))
            .Select(k => $"Access:TicketKeys:{k.Key} must be base64 of at least {AccessOptions.MinKeyBytes} bytes, with an id from 1 to {short.MaxValue}.")
            .ToList();
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsLongEnough(string key)
    {
        var bytes = new byte[key.Length];
        return Convert.TryFromBase64String(key, bytes, out var length) && length >= AccessOptions.MinKeyBytes;
    }
}
