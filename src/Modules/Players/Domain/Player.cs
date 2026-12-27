using System.Linq.Expressions;
using Common.Text;

namespace Players.Domain;

internal enum Position
{
    Goalkeeper,
    Defender,
    Midfielder,
    Forward,
}

/// <summary>Only sets the starting rating. Never leaves the module: no response, no contract.</summary>
internal enum Experience
{
    Rare,
    Regular,
    Club,
}

/// <summary>Rule F20. A photo waits for people (<c>ManualReview</c>), there is no automatic check yet.</summary>
internal enum SelfieStatus
{
    None,
    AutoChecked,
    ManualReview,
    Rejected,
}

internal sealed class Player
{
    public const int MaxPhotoBytes = 10 * 1024 * 1024;

    private Player()
    {
    }

    /// <summary>The user id of Identity.</summary>
    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary><see cref="NameText.Fold"/> of the name: for search and for the order by name.</summary>
    public string NameSearch { get; private set; } = null!;

    public Position Position { get; private set; }

    public string District { get; private set; } = null!;

    public Experience Experience { get; private set; }

    /// <summary>The last <c>rating_after</c> of the log. Show it only through <see cref="VisibleRating"/>.</summary>
    public int Rating { get; private set; }

    public int RatedMatches { get; private set; }

    public SelfieStatus SelfieStatus { get; private set; }

    public DateTimeOffset? SelfieUpdatedAt { get; private set; }

    /// <summary>Key in the storage, never leaves the server.</summary>
    public string? PhotoKey { get; private set; }

    public string? PhotoType { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The profile and the first line of its rating log; save both.</summary>
    public static (Player Player, RatingChange Start) Create(
        Guid userId, string name, Position position, string district, Experience experience, PlayersOptions options, DateTimeOffset now)
    {
        var player = new Player
        {
            Id = userId,
            Experience = experience,
            Rating = options.StartRating(experience),
            CreatedAt = now,
        };
        player.Update(name, position, district);
        return (player, RatingChange.Start(player, now));
    }

    public static Expression<Func<Player, bool>> Rated(int newMatches) => p => p.RatedMatches >= newMatches;

    public bool IsNew(int newMatches) => RatedMatches < newMatches;

    public int? VisibleRating(int newMatches) => IsNew(newMatches) ? null : Rating;

    public void Update(string name, Position position, string district)
    {
        Name = NameText.Clean(name);
        NameSearch = NameText.Fold(Name);
        Position = position;
        District = district;
    }

    /// <summary>One rated match: the new value here and the line for the log; save both.</summary>
    public RatingChange ApplyMatch(Guid matchId, int delta, PlayersOptions options, DateTimeOffset now)
    {
        var wasNew = IsNew(options.NewMatches);
        Rating += delta;
        RatedMatches++;
        return RatingChange.Match(this, matchId, delta, options.KFactor(wasNew), wasNew, now);
    }

    /// <summary>Not a rated match: a new player does not become a known one by staying away.</summary>
    public RatingChange ApplyPenalty(Guid matchId, RatingChangeKind kind, PlayersOptions options, DateTimeOffset now)
    {
        Rating -= options.Penalty;
        return RatingChange.OfPenalty(this, matchId, kind, -options.Penalty, IsNew(options.NewMatches), now);
    }

    /// <summary>The key of the photo this one replaces, if any.</summary>
    public string? SetPhoto(string key, string type, DateTimeOffset now)
    {
        var replaced = PhotoKey;
        PhotoKey = key;
        PhotoType = type;
        SelfieStatus = SelfieStatus.ManualReview;
        SelfieUpdatedAt = now;
        return replaced;
    }
}

internal enum RatingChangeKind
{
    Start,
    Match,

    /// <summary>Left after the free time, and nobody took the place.</summary>
    LateLeave,

    /// <summary>Had a place and did not come.</summary>
    NoShow,
}

/// <summary>One line of the append-only rating log. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class RatingChange
{
    /// <summary>Assigned by the database, in the order of the changes.</summary>
    public long Id { get; init; }

    public Guid PlayerId { get; init; }

    public RatingChangeKind Kind { get; init; }

    /// <summary>Null only for the start. Unique per player: a repeated event cannot count a match twice.</summary>
    public Guid? MatchId { get; init; }

    public int Delta { get; init; }

    public int RatingAfter { get; init; }

    /// <summary>Only for a match.</summary>
    public short? KFactor { get; init; }

    /// <summary>
    /// The player was "Yeni" before this line. Such a line stays hidden for ever: with the rating of today it would tell the
    /// start, and the start tells the experience.
    /// </summary>
    public bool WasNew { get; init; }

    public DateTimeOffset At { get; init; }

    public static RatingChange Start(Player player, DateTimeOffset now) =>
        new() { PlayerId = player.Id, Kind = RatingChangeKind.Start, RatingAfter = player.Rating, WasNew = true, At = now };

    public static RatingChange Match(Player player, Guid matchId, int delta, int kFactor, bool wasNew, DateTimeOffset now) => new()
    {
        PlayerId = player.Id,
        Kind = RatingChangeKind.Match,
        MatchId = matchId,
        Delta = delta,
        RatingAfter = player.Rating,
        KFactor = (short)kFactor,
        WasNew = wasNew,
        At = now,
    };

    public static RatingChange OfPenalty(
        Player player, Guid matchId, RatingChangeKind kind, int delta, bool wasNew, DateTimeOffset now) => new()
    {
        PlayerId = player.Id,
        Kind = kind,
        MatchId = matchId,
        Delta = delta,
        RatingAfter = player.Rating,
        WasNew = wasNew,
        At = now,
    };
}
