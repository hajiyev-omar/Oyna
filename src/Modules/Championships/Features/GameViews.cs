using Championships.Data;
using Championships.Domain;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using Teams.Contracts;

namespace Championships.Features;

internal sealed record SlotView(Guid FieldId, string FieldName, string ComplexName, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    public static SlotView? Of(GameSlot? slot) =>
        slot is null ? null : new(slot.FieldId, slot.FieldName, slot.ComplexName, slot.StartsAt, slot.EndsAt);
}

internal sealed record GoalView(Guid PlayerId, string Name, Guid TeamId, int Count);

/// <param name="WinnerTeamId">Null for a draw in a group.</param>
internal sealed record ResultView(
    string Kind, int ScoreA, int ScoreB, int? PenaltiesA, int? PenaltiesB, Guid? WinnerTeamId, IReadOnlyList<GoalView> Goals);

/// <param name="FromA">Where the team comes from, see <see cref="Game.FromA"/>.</param>
/// <param name="IsLive">By the clock, and no result yet.</param>
internal record GameView(
    Guid Id,
    int Number,
    string Stage,
    string? Group,
    int? Round,
    TeamName? TeamA,
    TeamName? TeamB,
    string? FromA,
    string? FromB,
    SlotView? Slot,
    bool IsLive,
    ResultView? Result);

/// <summary>For the admin: the change that is being done, and the number a new result needs.</summary>
internal sealed record AdminGameView : GameView
{
    public AdminGameView(GameView game, Game source)
        : base(game)
    {
        (ApplicationA, ApplicationB) = (source.ApplicationA, source.ApplicationB);
        PendingSlot = SlotView.Of(source.Pending);
        SlotProblem = source.SlotProblem?.ToString();
        ResultNo = source.ResultNo;
    }

    public Guid? ApplicationA { get; }

    public Guid? ApplicationB { get; }

    public SlotView? PendingSlot { get; }

    public string? SlotProblem { get; }

    public int ResultNo { get; }
}

/// <summary>The games of a championship with everything that is needed to show them.</summary>
internal sealed record ReadGames(
    IReadOnlyList<Game> Games, IReadOnlyList<GameView> Views, IReadOnlyList<Application> Teams,
    IReadOnlyDictionary<Guid, TeamName> Names, IReadOnlyDictionary<Guid, PlayerSummary> Players);

internal sealed class GameViews(ChampionshipsDbContext db, ITeamsQueries teams, IPlayersQueries players, TimeProvider clock)
{
    /// <summary>By number.</summary>
    public async Task<ReadGames> ReadAsync(Guid championshipId, CancellationToken cancellationToken)
    {
        var games = await db.Games.AsNoTracking().Include(g => g.Goals)
            .Where(g => g.ChampionshipId == championshipId).OrderBy(g => g.Number).ToListAsync(cancellationToken);
        var drawn = await db.Applications.AsNoTracking()
            .Where(a => a.ChampionshipId == championshipId && a.DrawOrder != null).OrderBy(a => a.DrawOrder).ToListAsync(cancellationToken);
        var teamIds = drawn.ToDictionary(a => a.Id, a => a.TeamId);
        var cards = await teams.GetCardsAsync([.. teamIds.Values], cancellationToken);
        var names = teamIds.ToDictionary(t => t.Key, t => new TeamName(t.Value, cards[t.Value].Name));
        var summaries = await players.GetSummariesAsync(
            [.. games.SelectMany(g => g.Goals).Select(g => g.PlayerId).Distinct()], cancellationToken);
        var now = clock.GetUtcNow();
        return new ReadGames(games, [.. games.Select(Of)], drawn, names, summaries);

        GameView Of(Game game) => new(
            game.Id,
            game.Number,
            game.Stage.ToString(),
            game.GroupNo is { } no ? GamePlan.GroupName(no) : null,
            game.Round,
            NameOf(game.ApplicationA),
            NameOf(game.ApplicationB),
            game.FromA,
            game.FromB,
            SlotView.Of(game.Slot),
            game.IsLive(now),
            game.Result is not { } result ? null : new ResultView(
                result.Kind.ToString(),
                result.ScoreA,
                result.ScoreB,
                result.PenaltiesA,
                result.PenaltiesB,
                result.Winner is { } side ? NameOf(game.TeamOf(side))!.Id : null,
                [
                    .. game.Goals.Select(g => new GoalView(g.PlayerId, summaries[g.PlayerId].Name, teamIds[g.ApplicationId], g.Count))
                        .OrderByDescending(g => g.Count).ThenBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.PlayerId),
                ]));

        TeamName? NameOf(Guid? applicationId) => applicationId is { } id ? names[id] : null;
    }

    public async Task<IReadOnlyList<AdminGameView>> AdminAsync(Guid championshipId, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(championshipId, cancellationToken);
        return [.. read.Views.Zip(read.Games, (view, game) => new AdminGameView(view, game))];
    }

    /// <summary>The game exists.</summary>
    public async Task<AdminGameView> AdminOneAsync(Guid championshipId, Guid gameId, CancellationToken cancellationToken) =>
        (await AdminAsync(championshipId, cancellationToken)).Single(g => g.Id == gameId);
}
