using System.Text;
using Microsoft.Extensions.Options;

namespace Common.Identity;

/// <summary>
/// Section <c>Jwt</c>. Identity signs access tokens with it and Api validates them. The key is a secret:
/// user-secrets or an environment variable (<c>Jwt__SigningKey</c>), never the repo.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinKeyBytes = 32;

    /// <summary>The user's session version at sign-in; Api compares it with the current one on every request.</summary>
    public const string SessionVersionClaim = "ver";

    public string SigningKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = "oyna";

    public string Audience { get; set; } = "oyna-api";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public byte[] KeyBytes() => Encoding.UTF8.GetBytes(SigningKey);
}

public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();
        if (Encoding.UTF8.GetByteCount(options.SigningKey) < JwtOptions.MinKeyBytes)
        {
            failures.Add($"Jwt:SigningKey must be at least {JwtOptions.MinKeyBytes} bytes. " +
                         "Set it with: dotnet user-secrets set \"Jwt:SigningKey\" \"$(openssl rand -base64 48)\" --project src/Api");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer) || string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Issuer and Jwt:Audience are required.");
        }

        if (options.AccessTokenLifetime <= TimeSpan.Zero)
        {
            failures.Add("Jwt:AccessTokenLifetime must be positive.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
