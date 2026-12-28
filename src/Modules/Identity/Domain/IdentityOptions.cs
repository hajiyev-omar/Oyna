using System.Text;
using Microsoft.Extensions.Options;

namespace Identity.Domain;

/// <summary>
/// Section <c>Identity</c>. <see cref="CodePepper"/> and <see cref="AdminPhones"/> are secrets (public repo):
/// user-secrets or environment variables only. The rest are defaults from the core document.
/// </summary>
internal sealed class IdentityOptions
{
    public const string SectionName = "Identity";
    public const int MinPepperBytes = 32;

    public string CodePepper { get; set; } = string.Empty;

    public string[] AdminPhones { get; set; } = [];

    /// <summary>
    /// Fixed code for test numbers (<see cref="Phone.IsTest"/>), so clients can sign in without reading the log.
    /// Development only: the app refuses to start with it anywhere else.
    /// </summary>
    public string? TestCode { get; set; }

    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(5);

    public int MaxAttemptsPerCode { get; set; } = 5;

    public TimeSpan ResendInterval { get; set; } = TimeSpan.FromSeconds(60);

    public int CodesPerPhonePerHour { get; set; } = 5;

    public int FailedVerifiesPerPhonePerHour { get; set; } = 10;

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>How long the platform blocks a player who did not come to matches.</summary>
    public int NoShowBlockDays { get; set; } = 7;
}

internal sealed class IdentityOptionsValidator : IValidateOptions<IdentityOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentityOptions options)
    {
        var failures = new List<string>();
        if (Encoding.UTF8.GetByteCount(options.CodePepper) < IdentityOptions.MinPepperBytes)
        {
            failures.Add($"Identity:CodePepper must be at least {IdentityOptions.MinPepperBytes} bytes. " +
                         "Set it with: dotnet user-secrets set \"Identity:CodePepper\" \"$(openssl rand -base64 48)\" --project src/Api");
        }

        failures.AddRange(options.AdminPhones
            .Where(p => !Phone.IsValid(p))
            .Select(p => $"Identity:AdminPhones contains '{Phone.Mask(p)}', which is not +994 followed by 9 digits."));

        if (options.TestCode is { } testCode && (testCode.Length != 6 || !testCode.All(char.IsAsciiDigit)))
        {
            failures.Add("Identity:TestCode must be 6 digits.");
        }

        if (options.CodeLifetime <= TimeSpan.Zero || options.ResendInterval < TimeSpan.Zero
            || options.RefreshTokenLifetime <= TimeSpan.Zero)
        {
            failures.Add("Identity: lifetimes must be positive.");
        }

        if (options.MaxAttemptsPerCode < 1 || options.CodesPerPhonePerHour < 1 || options.FailedVerifiesPerPhonePerHour < 1
            || options.NoShowBlockDays < 1)
        {
            failures.Add("Identity: limits must be at least 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
