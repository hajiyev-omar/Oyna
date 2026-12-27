using Common.Text;
using Microsoft.EntityFrameworkCore;
using Teams.Domain;

namespace Teams.Data;

/// <summary>
/// Six teams of the seeded players for local work and eight more for the championships, with players of their own. Matches do not exist yet, so the rating logs point to made-up match
/// ids. A team that is there, or whose name is taken, is left alone.
/// </summary>
internal static class DevelopmentSeed
{
    private const int KNew = 48;
    private const int KRegular = 24;
    private const int LossPoints = 5;

    /// <param name="Players">Indexes of the seeded players: the captain, the deputy, the others.</param>
    /// <param name="Results">Oldest first: W, D, L.</param>
    internal sealed record Spec(
        string Name, string District, string Format, JoinPolicy JoinPolicy, int Rating, string Results, int[] Players)
    {
        public int? Invites { get; init; }

        public int? AskedBy { get; init; }
    }

    internal static readonly Spec[] Specs =
    [
        new("Yasamal FC", "Yasamal", "5x5", JoinPolicy.ByRequest, 1620, "WWWWWWLWDLWLWWLWDLWWDLWW", [0, 5, 10, 6, 11, 12, 8, 9, 3, 7, 13, 17])
        {
            AskedBy = 15,
        },
        new("Baku Lions", "Nəsimi", "5x5", JoinPolicy.ByInvitation, 1590, "WWWLWWDWLWWLWWWLWDWLWWLWDW", [4, 1, 2, 3, 14, 16, 18, 19, 6, 7, 8, 9, 12, 13])
        {
            Invites = 0,
        },
        new("Old Boys", "Nizami", "7x7", JoinPolicy.Everyone, 1420, "WLWWDWLWWLDWLW", [8, 10, 1, 2, 3, 5, 6, 7, 9, 11, 12, 13, 14, 16, 18, 19]),
        new("Xətai United", "Xətai", "6x6", JoinPolicy.ByRequest, 1410, "WWLWDWWLWW", [15, 9, 2, 11, 14, 18, 13, 16]),
        new("Nəsimi 7", "Nəsimi", "7x7", JoinPolicy.ByInvitation, 1320, "WLDWLWLW", [2, 1, 3, 4, 7, 15, 19, 12]),
        new("Gənclik", "Nərimanov", "5x5", JoinPolicy.Everyone, 1215, "WL", [17, 16, 18, 19]),
        More(0, "Binə Stars", "Xəzər", 1560, "WWLWWWDWWLWWWLWWLWWWDWW"),
        More(1, "Badamdar FC", "Səbail", 1530, "WWWLWWDWWLWWWLWWLWDW"),
        More(2, "Günəşli", "Suraxanı", 1480, "WWLWWDWWLWWWLWWDW"),
        More(3, "Bilgəh Dalğa", "Sabunçu", 1450, "WWDWLWWLWWWDW"),
        More(4, "Əhmədli FC", "Xətai", 1380, "WLWWDWLWW"),
        More(5, "Mərdəkan 11", "Xəzər", 1350, "WWLWDWLW"),
        More(6, "Biləcəri United", "Binəqədi", 1310, "WLWDWLW"),
        More(7, "Lökbatan", "Qaradağ", 1220, "WL"),
    ];

    /// <summary>Eight players each, after the first twenty.</summary>
    private static Spec More(int index, string name, string district, int rating, string results) =>
        new(name, district, "5x5", JoinPolicy.ByRequest, rating, results, [.. Enumerable.Range(20 + (index * 8), 8)]);

    /// <returns>The ids of the teams in this order, also when a name was taken and there is no such team.</returns>
    public static async Task<IReadOnlyList<Guid>> RunAsync(
        TeamsDbContext db, IReadOnlyList<Guid> playerIds, TeamsOptions options, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var keys = Specs.Select(s => NameText.Fold(s.Name)).ToList();
        var ids = Specs.Select((_, i) => TeamId(i)).ToList();
        var present = await db.Teams
            .Where(t => ids.Contains(t.Id) || keys.Contains(t.NameKey))
            .Select(t => new { t.Id, t.NameKey })
            .ToListAsync(cancellationToken);
        for (var i = 0; i < Specs.Length; i++)
        {
            if (!present.Any(p => p.Id == ids[i] || p.NameKey == keys[i]))
            {
                Add(db, i, playerIds, options, now);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return ids;
    }

    private static Guid TeamId(int index) => Guid.Parse($"5eed0000-0000-4000-a000-{index:D12}");

    private static void Add(TeamsDbContext db, int index, IReadOnlyList<Guid> playerIds, TeamsOptions options, DateTimeOffset now)
    {
        var spec = Specs[index];
        var teamId = TeamId(index);
        var lastMatch = now.AddDays(-1);
        var createdAt = lastMatch.AddDays(-7 * spec.Results.Length);
        var (team, captain, start) = Team.Create(
            teamId,
            playerIds[spec.Players[0]],
            requestId: teamId,
            new TeamDetails(spec.Name, spec.District, spec.Format, spec.JoinPolicy),
            options.StartRating,
            createdAt);
        db.Teams.Add(team);
        db.Members.Add(captain);
        db.RatingChanges.Add(start);

        for (var place = 2; place <= spec.Players.Length; place++)
        {
            var role = place == 2 ? TeamRole.Deputy : TeamRole.Player;
            db.Members.Add(new Member(teamId, playerIds[spec.Players[place - 1]], place, role, createdAt.AddHours(place)));
        }

        var deltas = Deltas(spec, options.StartRating);
        for (var match = 0; match < deltas.Count; match++)
        {
            db.RatingChanges.Add(team.ApplyMatch(
                Guid.Parse($"5eed0000-0000-4000-b000-{index:D4}{match:D8}"),
                ResultOf(spec.Results[match]),
                deltas[match],
                KOf(match),
                lastMatch.AddDays(-7 * (deltas.Count - 1 - match))));
        }

        if (spec.Invites is { } invited)
        {
            db.OpenJoins.Add(Open(teamId, playerIds[invited], JoinKind.Invitation, captain.PlayerId, now));
        }

        if (spec.AskedBy is { } asker)
        {
            db.OpenJoins.Add(Open(teamId, playerIds[asker], JoinKind.Request, playerIds[asker], now));
        }
    }

    /// <summary>A loss costs a little, a draw nothing, and the wins share the rest by their K: the end is the wanted rating.</summary>
    internal static IReadOnlyList<int> Deltas(Spec spec, int startRating)
    {
        var points = spec.Rating - startRating + (LossPoints * spec.Results.Count(r => r == 'L'));
        var weight = spec.Results.Select((r, i) => r == 'W' ? KOf(i) : 0).Sum();
        var (seen, given) = (0, 0);
        return
        [
            .. spec.Results.Select((r, i) =>
            {
                if (r != 'W')
                {
                    return r == 'L' ? -LossPoints : 0;
                }

                seen += KOf(i);
                var delta = (points * seen / weight) - given;
                given += delta;
                return delta;
            }),
        ];
    }

    internal static int KOf(int match) => match < 5 ? KNew : KRegular;

    private static MatchResult ResultOf(char result) => result switch
    {
        'W' => MatchResult.Win,
        'D' => MatchResult.Draw,
        _ => MatchResult.Loss,
    };

    private static OpenJoin Open(Guid teamId, Guid playerId, JoinKind kind, Guid createdBy, DateTimeOffset now) =>
        new() { TeamId = teamId, PlayerId = playerId, Kind = kind, CreatedBy = createdBy, CreatedAt = now };
}
