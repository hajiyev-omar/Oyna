using Microsoft.Extensions.Options;

namespace Matches.Domain;

/// <summary>Section <c>Matches</c>.</summary>
internal sealed class MatchesOptions
{
    public const string SectionName = "Matches";

    /// <summary>The page of M-19b; the code of the match follows.</summary>
    public string InviteUrl { get; set; } = "https://oyna.az/d/";
}

internal sealed class MatchesOptionsValidator : IValidateOptions<MatchesOptions>
{
    public ValidateOptionsResult Validate(string? name, MatchesOptions options) =>
        Uri.TryCreate(options.InviteUrl, UriKind.Absolute, out _) && options.InviteUrl.EndsWith('/')
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Matches:InviteUrl must be an absolute URL with a slash at the end.");
}
