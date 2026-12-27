using Bookings.Contracts;
using Championships.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Championships.Data;

/// <summary>
/// A championship in every status for local work, made with the rules of the domain. Another one of a kind is added only when the last
/// one has moved on: its registration has ended, it was started, finished, published or deleted, or somebody has entered the score that
/// the running one waits for. Also repairs championships from the time before there were games. No lines in the log: no admin did it.
/// </summary>
internal static class DevelopmentSeed
{
    private const string IdPrefix = "5eed0000-0000-4000-d000-";
    private const int SquadSize = 8;
    private const int Yasamal = 0;
    private const int Lions = 1;
    private const int FirstMore = 6;   // teams 6 to 13 have eight players each and share nobody

    private static readonly Guid AdminId = Guid.Parse("5eed0000-0000-4000-e000-000000000001");
    private static readonly Guid[] ComplexIds =
        [Guid.Parse("5eed0000-0000-4000-8000-000000000001"), Guid.Parse("5eed0000-0000-4000-8000-000000000002")];

    /// <summary>In this squad of Baku Lions is number 9, who also plays for Yasamal FC: "Başqa komandada" on M-44.</summary>
    private static readonly int[] LionsSquad = [4, 1, 2, 14, 16, 18, 19, 9];

    /// <summary>The number of a kind is a part of the ids. The days count from today, the past is negative.</summary>
    /// <param name="Teams">Approved teams.</param>
    /// <param name="Waiting">Teams that wait for a decision.</param>
    private sealed record Kind(
        int Number, ChampionshipStatus Status, ChampionshipForm Form, int PublishedOn, int[] Teams, int[] Waiting, int? Rejected = null);

    /// <returns>The hours of the seeded games, for Bookings.</returns>
    public static async Task<IReadOnlyList<(Guid GameId, long RequestNo, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)>> RunAsync(
        ChampionshipsDbContext db,
        IDbContextOutbox<ChampionshipsDbContext> outbox,
        ITeamsQueries teams,
        IFieldsQueries fields,
        IBookingsQueries bookings,
        IReadOnlyList<Guid> teamIds,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // A team can be missing: a name was taken, or somebody has changed the team since the last run.
        var cards = await teams.GetCardsAsync(teamIds, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var hours = await SeedHours.LoadAsync(db, fields, bookings, BakuTime.DateOf(now), cancellationToken);
        var games = new GameSeed(db, hours, AdminId, now);
        await RepairAsync(db, games, cancellationToken);
        foreach (var kind in Kinds(BakuTime.DateOf(now)))
        {
            var present = (await db.Championships.AsNoTracking().ToListAsync(cancellationToken))
                .Where(c => c.Id.ToString().StartsWith(Prefix(kind.Number), StringComparison.Ordinal)).ToList();
            if (present.Any(c => IsStillThere(c, kind, now)) || (kind.Status == ChampionshipStatus.Running
                && await RefreshAsync(db, games, [.. present.Select(c => c.Id)], teamIds[Yasamal], cancellationToken)))
            {
                continue;
            }

            var (championship, approved) = Add(db, kind, present.Count + 1, cards, teamIds, playerIds, now);
            if (kind.Status == ChampionshipStatus.Running)
            {
                await games.PlayUntilOneScoreIsMissingAsync(games.CreateGames(championship, approved), teamIds[Yasamal], cancellationToken);
            }
            else if (kind.Status == ChampionshipStatus.Finished)
            {
                await games.PlayLeagueAsync(games.CreateGames(championship, approved), cancellationToken);
            }

            if (championship.NextStepAt is { } next)
            {
                await outbox.ScheduleAsync(new ChampionshipsModule.DateReached(championship.Id), next + Championship.TimerDelay);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
        return
        [
            .. (await db.Games.AsNoTracking().ToListAsync(cancellationToken))
                .Where(g => g.Slot is not null && g.ChampionshipId.ToString().StartsWith(IdPrefix, StringComparison.Ordinal))
                .Select(g => (g.Id, g.RequestNo, g.Slot!.FieldId, g.Slot.StartsAt, g.Slot.EndsAt)),
        ];
    }

    /// <summary>
    /// Nothing may be running with groups and without games, or finished without a winner: the call that finished a championship by hand
    /// is gone. The seeded ones are played as well; anything else gets its games, and the admin goes on.
    /// </summary>
    private static async Task RepairAsync(ChampionshipsDbContext db, GameSeed games, CancellationToken cancellationToken)
    {
        var broken = await db.Championships
            .Where(c => c.GroupsFormedAt != null && c.Status != ChampionshipStatus.Cancelled && !db.Games.Any(g => g.ChampionshipId == c.Id))
            .ToListAsync(cancellationToken);
        foreach (var championship in broken)
        {
            var approved = await db.Applications.Include(a => a.Squad)
                .Where(a => a.ChampionshipId == championship.Id && a.Status == ApplicationStatus.Approved).ToListAsync(cancellationToken);
            championship.ReturnToGames();
            var tournament = games.CreateGames(championship, approved);
            if (IsOf(championship, ChampionshipKinds.Running))
            {
                await games.PlayGroupsAsync(tournament, cancellationToken);
            }
            else if (IsOf(championship, ChampionshipKinds.Finished))
            {
                await games.PlayLeagueAsync(tournament, cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>One that still waits for the score, with the semi-finals tomorrow.</summary>
    private static async Task<bool> RefreshAsync(
        ChampionshipsDbContext db, GameSeed games, IReadOnlyCollection<Guid> ids, Guid hero, CancellationToken cancellationToken)
    {
        foreach (var championship in await db.Championships.Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken))
        {
            if (await games.RefreshAsync(await games.LoadAsync(championship, cancellationToken), hero, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Numbers of the kinds that have games.</summary>
    private static class ChampionshipKinds
    {
        public const int Running = 4;
        public const int Finished = 5;
    }

    private static bool IsOf(Championship championship, int kind) =>
        championship.Id.ToString().StartsWith(Prefix(kind), StringComparison.Ordinal);

    private static string Prefix(int kind) => $"{IdPrefix}{kind:D4}";

    private static bool IsStillThere(Championship championship, Kind kind, DateTimeOffset now) =>
        championship.Status == kind.Status && championship.Status switch
        {
            ChampionshipStatus.Registration => championship.IsRegistrationOpen(now),
            ChampionshipStatus.Closed => championship.StartsOn > BakuTime.DateOf(now),
            ChampionshipStatus.Running => false,   // see RefreshAsync
            _ => true,
        };

    private static Kind[] Kinds(DateOnly today) =>
    [
        // Ömər can apply here with Yasamal FC.
        new(1, ChampionshipStatus.Registration,
            Form("Qış Kuboku", "Зимний кубок", "Winter Cup", PlaySystem.GroupsPlayOff, 16, today, 14, 16, 7) with { MinTeamRating = 1300 },
            PublishedOn: -5, Teams: More(4), Waiting: [Lions, FirstMore + 4, FirstMore + 5], Rejected: FirstMore + 6),

        // One approval away from full.
        new(2, ChampionshipStatus.Registration,
            Form("Yasamal Açıq Kuboku", "Открытый кубок Ясамала", "Yasamal Open", PlaySystem.GroupsPlayOff, 8, today, 12, 13, 5),
            PublishedOn: -9, Teams: More(7), Waiting: [FirstMore + 7]),

        // Every team is decided: the groups can be formed.
        new(3, ChampionshipStatus.Closed,
            Form("Novruz Kuboku", "Кубок Новруз", "Novruz Cup", PlaySystem.GroupsPlayOff, 8, today, 6, 8, -1),
            PublishedOn: -15, Teams: More(8), Waiting: []),

        // One score is missing: then Yasamal FC knows who comes tomorrow.
        new(ChampionshipKinds.Running, ChampionshipStatus.Running,
            Form("Bakı Şəhər Kuboku", "Кубок города Баку", "Baku City Cup", PlaySystem.GroupsPlayOff, 8, today, -6, 9, -10),
            PublishedOn: -24, Teams: [Yasamal, .. More(7)], Waiting: []),
        new(ChampionshipKinds.Finished, ChampionshipStatus.Finished,
            Form("Payız Liqası", "Осенняя лига", "Autumn League", PlaySystem.League, 6, today, -40, -10, -45),
            PublishedOn: -60, Teams: More(6), Waiting: []),
        new(6, ChampionshipStatus.Cancelled,
            Form("Yay Pley-offu", "Летний плей-офф", "Summer Play-off", PlaySystem.PlayOff, 8, today, 4, 5, -3),
            PublishedOn: -12, Teams: More(2), Waiting: []),

        // For companies, not finished. Its days are near enough for the warning about full complexes.
        new(7, ChampionshipStatus.Draft,
            Form("Korporativ Liqa", "Корпоративная лига", "Corporate League", PlaySystem.League, 8, today, 2, 6, 1) with
            {
                NameEn = null, RegistrationUntil = null, CorporateOnly = true,
            },
            PublishedOn: 0, Teams: [], Waiting: []),
    ];

    private static int[] More(int count) => [.. Enumerable.Range(FirstMore, count)];

    private static ChampionshipForm Form(
        string az, string ru, string en, PlaySystem system, int places, DateOnly today, int starts, int ends, int registration) => new(
        az, ru, en, "5x5", system, places, today.AddDays(starts), today.AddDays(ends), today.AddDays(registration), SquadSize, ComplexIds,
        CorporateOnly: false, MinTeamRating: null, EntryFeeMinor: 4000, FirstPrizeMinor: 80000, SecondPrizeMinor: 30000, ThirdPrizeMinor: null);

    private static (Championship Championship, IReadOnlyList<Application> Approved) Add(
        ChampionshipsDbContext db,
        Kind kind,
        int number,
        IReadOnlyDictionary<Guid, TeamCard> cards,
        IReadOnlyList<Guid> teamIds,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now)
    {
        var publishedAt = now.AddDays(kind.PublishedOn);
        var suffix = number == 1 ? string.Empty : $" {number}";
        var championship = Championship.Create(
            Guid.Parse($"{Prefix(kind.Number)}{number:D8}"),
            AdminId,
            kind.Form with
            {
                NameAz = kind.Form.NameAz + suffix, NameRu = kind.Form.NameRu + suffix, NameEn = kind.Form.NameEn is { } en ? en + suffix : null,
            },
            publishedAt.AddHours(-1));
        db.Championships.Add(championship);
        if (kind.Status == ChampionshipStatus.Draft)
        {
            return (championship, []);
        }

        Do(championship.Publish(championship.Version, publishedAt));
        var approved = kind.Teams.Select((team, i) => Apply(team, i)).OfType<Application>().ToList();
        for (var i = 0; i < approved.Count; i++)
        {
            approved[i].Approve(AdminId, i + 1, approved[i].AppliedAt.AddHours(5));
        }

        for (var i = 0; i < kind.Waiting.Length; i++)
        {
            Apply(kind.Waiting[i], kind.Teams.Length + i);
        }

        if (kind.Rejected is { } rejected && Apply(rejected, order: 0) is { } refused)
        {
            refused.Reject(AdminId, "Heyətdə iki oyunçunun adı səhvdir, düzəldib yenidən göndərin", refused.AppliedAt.AddHours(3));
        }

        switch (kind.Status)
        {
            case ChampionshipStatus.Cancelled:
                championship.Advance(now.AddHours(-2));
                Do(championship.Cancel("Komanda sayı kifayət etmədi"));
                break;
            case ChampionshipStatus.Running or ChampionshipStatus.Finished:
                var closedAt = BakuTime.DayStart(kind.Form.RegistrationUntil!.Value.AddDays(1)).AddHours(10);
                championship.Advance(closedAt);
                Do(GroupPlan.Form(championship, approved, cards, closedAt));
                championship.Advance(now);   // the last score finishes it
                break;
            default:
                championship.Advance(now);
                break;
        }

        return (championship, approved);

        // Every three hours after the publishing. Null when the team cannot give a squad.
        Application? Apply(int team, int order)
        {
            if (cards.GetValueOrDefault(teamIds[team]) is not { Players.Count: >= SquadSize } card)
            {
                return null;
            }

            var wanted = team == Lions ? [.. LionsSquad.Select(p => playerIds[p])] : card.Players.Take(SquadSize).ToList();
            var application = Application.Create(
                Guid.Parse($"5eed0000-0000-4000-d001-{kind.Number:D2}{number:D6}{team:D4}"), championship, card.Id, card.CaptainId,
                wanted.All(card.Players.Contains) ? wanted : card.Players.Take(SquadSize), publishedAt.AddHours(3 * (order + 1)));
            db.Applications.Add(application);
            return application;
        }
    }

    private static void Do(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"The seed breaks a rule: {result.Error.Code}.");
        }
    }
}
