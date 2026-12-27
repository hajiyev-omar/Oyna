using Microsoft.Extensions.Options;

namespace Matches.Domain;

/// <summary>Section <c>Matches</c>.</summary>
internal sealed class MatchesOptions
{
    public const string SectionName = "Matches";

    /// <summary>The page of M-19b; the code of the match follows.</summary>
    public string InviteUrl { get; set; } = "https://oyna.az/d/";

    /// <summary>From the accepted score: until then a player can dispute it, and the rating waits.</summary>
    public TimeSpan DisputeWindow { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// From the end of the match to the rating: Access takes entries made without internet for so long. Shorter only where
    /// nobody sends them, as in Development.
    /// </summary>
    public TimeSpan OfflineEntryWait { get; set; } = TimeSpan.FromHours(24);

    /// <summary>The time a moderator promises for an answer; only shown.</summary>
    public TimeSpan DisputeDue { get; set; } = TimeSpan.FromHours(48);
}

internal sealed class MatchesOptionsValidator : IValidateOptions<MatchesOptions>
{
    public ValidateOptionsResult Validate(string? name, MatchesOptions options)
    {
        if (!Uri.TryCreate(options.InviteUrl, UriKind.Absolute, out _) || !options.InviteUrl.EndsWith('/'))
        {
            return ValidateOptionsResult.Fail("Matches:InviteUrl must be an absolute URL with a slash at the end.");
        }

        TimeSpan[] times = [options.DisputeWindow, options.OfflineEntryWait, options.DisputeDue];
        return times.Any(t => t <= TimeSpan.Zero)
            ? ValidateOptionsResult.Fail("Matches:DisputeWindow, OfflineEntryWait and DisputeDue must be positive.")
            : ValidateOptionsResult.Success;
    }
}
