using Microsoft.Extensions.Options;

namespace Players.Domain;

/// <summary>Rule F21 of docs/core-booking.md.</summary>
internal sealed class PlayersOptions
{
    public const string SectionName = "Players";

    public int StartRatingRare { get; init; } = 1100;

    public int StartRatingRegular { get; init; } = 1200;

    public int StartRatingClub { get; init; } = 1300;

    /// <summary>
    /// Until this many rated matches a player is "Yeni" and nobody sees the rating: the start would tell the experience.
    /// </summary>
    public int NewMatches { get; init; } = 10;

    /// <summary>
    /// A photo cannot be replaced this long before a match and during it, so that nobody comes with the ticket of a friend and
    /// their own face in it. The first photo is always welcome.
    /// </summary>
    public TimeSpan PhotoLock { get; init; } = TimeSpan.FromHours(2);

    public int StartRating(Experience experience) => experience switch
    {
        Experience.Rare => StartRatingRare,
        Experience.Regular => StartRatingRegular,
        Experience.Club => StartRatingClub,
        _ => throw new ArgumentOutOfRangeException(nameof(experience)),
    };
}

internal sealed class PlayersOptionsValidator : IValidateOptions<PlayersOptions>
{
    public ValidateOptionsResult Validate(string? name, PlayersOptions options)
    {
        int[] starts = [options.StartRatingRare, options.StartRatingRegular, options.StartRatingClub];
        if (starts.Any(s => s <= 0))
        {
            return ValidateOptionsResult.Fail("Players:StartRating* must be positive.");
        }

        return options.NewMatches < 1
            ? ValidateOptionsResult.Fail("Players:NewMatches must be at least 1, otherwise the rating shows the experience.")
            : ValidateOptionsResult.Success;
    }
}
