using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Common.Text;

namespace Teams.Domain;

internal enum JoinPolicy
{
    ByInvitation,
    ByRequest,
    Everyone,
}

/// <summary>What the captain fills in on M-30. The name is cleaned.</summary>
internal sealed record TeamDetails(string Name, string District, string Format, JoinPolicy JoinPolicy)
{
    /// <summary>To tell a repeated request from another one with the same id.</summary>
    public byte[] Hash() => SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', Name, District, Format, JoinPolicy)));
}

internal sealed class Team
{
    public const int MaxLogoBytes = 10 * 1024 * 1024;
    public const int MinLogoPixels = 256;

    public static readonly IReadOnlyList<string> Formats = ["5x5", "6x6", "7x7"];

    private Team()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary><see cref="NameText.Fold"/> of the name. Unique.</summary>
    public string NameKey { get; private set; } = null!;

    public string District { get; private set; } = null!;

    public string Format { get; private set; } = null!;

    public JoinPolicy JoinPolicy { get; private set; }

    /// <summary>The last <c>rating_after</c> of the log. Show it only through <see cref="VisibleRating"/>.</summary>
    public int Rating { get; private set; }

    public int RatedMatches { get; private set; }

    /// <summary>Key in the storage, never leaves the server.</summary>
    public string? LogoKey { get; private set; }

    public string? LogoType { get; private set; }

    public DateTimeOffset? LogoUpdatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    /// <summary>From the client, unique per creator (rule 6).</summary>
    public Guid RequestId { get; private set; }

    public byte[] RequestHash { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The team, its captain and the first line of its rating log; save all three.</summary>
    public static (Team Team, Member Captain, RatingChange Start) Create(
        Guid id, Guid captainId, Guid requestId, TeamDetails details, int startRating, DateTimeOffset now)
    {
        var team = new Team
        {
            Id = id,
            Rating = startRating,
            CreatedBy = captainId,
            RequestId = requestId,
            RequestHash = details.Hash(),
            CreatedAt = now,
        };
        team.Update(details);
        return (team, new Member(id, captainId, place: 1, TeamRole.Captain, now), RatingChange.Start(team, now));
    }

    public static Expression<Func<Team, bool>> Rated(int newMatches) => t => t.RatedMatches >= newMatches;

    public bool IsNew(int newMatches) => RatedMatches < newMatches;

    public int? VisibleRating(int newMatches) => IsNew(newMatches) ? null : Rating;

    public void Update(TeamDetails details)
    {
        Name = details.Name;
        NameKey = NameText.Fold(details.Name);
        District = details.District;
        Format = details.Format;
        JoinPolicy = details.JoinPolicy;
    }

    /// <summary>One rated match: the new value here and the line for the log; save both.</summary>
    public RatingChange ApplyMatch(Guid matchId, MatchResult result, int delta, int kFactor, DateTimeOffset now)
    {
        Rating += delta;
        RatedMatches++;
        return RatingChange.Match(this, matchId, result, delta, kFactor, now);
    }

    /// <summary>A result of a championship game, by the rules of <see cref="GameRating"/>.</summary>
    /// <param name="result">Null when it does not count.</param>
    public RatingChange ApplyGame(
        GameOutcome game, MatchResult? result, int delta, GameSnapshot? snapshot, bool isFirst, bool wasCounted, DateTimeOffset now)
    {
        Rating += delta;
        RatedMatches += (result is null ? 0 : 1) - (wasCounted ? 1 : 0);
        return RatingChange.Game(this, game, result, delta, snapshot, isFirst, now);
    }

    /// <summary>The key of the logo this one replaces, if any.</summary>
    public string? SetLogo(string key, string type, DateTimeOffset now)
    {
        var replaced = LogoKey;
        (LogoKey, LogoType, LogoUpdatedAt) = (key, type, now);
        return replaced;
    }
}

internal static partial class TeamName
{
    public const int MinLength = 2;
    public const int MaxLength = 40;

    /// <summary>Checks the cleaned name: a letter or digit first, then also spaces and <c>- ' . &amp;</c></summary>
    public static bool IsValid(string? name) =>
        name is not null && NameText.Clean(name) is { Length: >= MinLength and <= MaxLength } clean && Allowed().IsMatch(clean);

    [GeneratedRegex(@"^[\p{L}0-9][\p{L}\p{M}0-9 .&'’-]*\z")]
    private static partial Regex Allowed();
}
