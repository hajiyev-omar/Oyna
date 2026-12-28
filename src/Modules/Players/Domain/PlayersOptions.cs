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

    /// <summary>The most a match can change, for a new player and for the others.</summary>
    public int KNew { get; init; } = 48;

    public int KRegular { get; init; } = 24;

    /// <summary>Points for leaving late without a replacement and for not coming (F45).</summary>
    public int Penalty { get; init; } = 20;

    /// <summary>What new players count as when nobody in the match has a visible rating.</summary>
    public int DefaultRating { get; init; } = 1200;

    /// <summary>
    /// A photo cannot be replaced this long before a match and during it, so that nobody comes with the ticket of a friend and
    /// their own face in it. The first photo is always welcome.
    /// </summary>
    public TimeSpan PhotoLock { get; init; } = TimeSpan.FromHours(2);

    public int KFactor(bool isNew) => isNew ? KNew : KRegular;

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

        int[] steps = [options.KNew, options.KRegular, options.Penalty];
        if (steps.Any(s => s is <= 0 or > 400) || options.DefaultRating <= 0)
        {
            return ValidateOptionsResult.Fail("Players:KNew, KRegular and Penalty must be 1 to 400, DefaultRating positive.");
        }

        return options.NewMatches < 1
            ? ValidateOptionsResult.Fail("Players:NewMatches must be at least 1, otherwise the rating shows the experience.")
            : ValidateOptionsResult.Success;
    }
}
