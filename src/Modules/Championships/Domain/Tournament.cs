using System.Globalization;
using Common.Text;
using SharedKernel;

namespace Championships.Domain;

/// <summary>What the admin sends. The shape has been checked.</summary>
/// <param name="LoserTeamId">Only for a technical defeat.</param>
internal sealed record ResultForm(
    ResultKind Kind, int? ScoreA, int? ScoreB, int? PenaltiesA, int? PenaltiesB, IReadOnlyList<(Guid PlayerId, int Count)> Goals, Guid? LoserTeamId);

/// <summary>A line for the log of admins.</summary>
internal sealed record GameLogLine(Guid AdminId, AdminActionType Action, Guid GameId, string Details);

/// <summary>
/// A championship with its games, under the lock of its row: every rule about times, results and the bracket is here. Works only with
/// what it is given, so <c>GameStore</c> publishes the changes and looks at other championships.
/// </summary>
/// <param name="teams">Approved applications with their squads.</param>
internal sealed class Tournament(Championship championship, IReadOnlyCollection<Application> teams, IReadOnlyCollection<Game> games)
{
    private readonly Dictionary<Guid, Application> _teams = teams.ToDictionary(t => t.Id);
    private readonly Game[] _games = [.. games.OrderBy(g => g.Number)];

    /// <summary>Right after the groups are formed. The same groups give the same games.</summary>
    public static IEnumerable<Game> CreateGames(Championship championship, IEnumerable<Application> approved) => GamePlan
        .Create(championship.PlaySystem!.Value, [.. approved.Select(a => new DrawnTeam(a.Id, a.DrawOrder!.Value, a.GroupNo))])
        .Select(g => Game.Create(Guid.NewGuid(), championship.Id, g));

    public Championship Championship => championship;

    public IReadOnlyList<Game> Games => _games;

    public List<GameLogLine> Log { get; } = [];

    public Game? Find(Guid gameId) => _games.SingleOrDefault(g => g.Id == gameId);

    public Application TeamOf(Guid applicationId) => _teams[applicationId];

    public Guid? TeamIdOf(Guid? applicationId) => applicationId is { } id ? _teams[id].TeamId : null;

    // ---- the time ----

    /// <summary>Asks for the hour. Nothing happens when the game has it or is asking for it already.</summary>
    public Result Plan(Game game, GameSlot slot, Guid adminId, DateTimeOffset now)
    {
        if (CheckPlannable(game) is { } error)
        {
            return error;
        }

        if (slot.IsSameAs(game.Pending ?? game.Slot))
        {
            return Result.Success();
        }

        if (game.Pending is not null)
        {
            return ChampionshipsErrors.SlotPending;
        }

        if (slot.StartsAt <= now)
        {
            return ChampionshipsErrors.InvalidStart;
        }

        if (!championship.IsDayOfPlay(slot.StartsAt))
        {
            return ChampionshipsErrors.OutsideDays;
        }

        int[] wrong =
        [
            .. Earlier(game).Where(g => g.Times.Any(t => t.EndsAt > slot.StartsAt))
                .Concat(_games.Where(g => Earlier(g).Contains(game) && g.Times.Any(t => t.StartsAt < slot.EndsAt)))
                .Select(g => g.Number).Order(),
        ];
        if (wrong.Length > 0)
        {
            return ChampionshipsErrors.WrongOrder(wrong);
        }

        Guid[] busy =
        [
            .. new[] { game.ApplicationA, game.ApplicationB }.OfType<Guid>()
                .Where(t => _games.Any(g => g != game && g.Has(t) && g.Times.Any(slot.Overlaps)))
                .Select(t => _teams[t].TeamId),
        ];
        if (busy.Length > 0)
        {
            return ChampionshipsErrors.TeamBusy(busy);
        }

        game.Ask(slot, adminId);
        return Result.Success();
    }

    public void RenameField(Guid fieldId, string fieldName, string complexName, DateTimeOffset now) =>
        Array.ForEach(_games, g => g.RenameField(fieldId, fieldName, complexName, now));

    public Result Clear(Game game, Guid adminId)
    {
        if (CheckPlannable(game) is { } error)
        {
            return error;
        }

        ClearTime(game, adminId);
        return Result.Success();
    }

    /// <summary>The answer of Bookings. Late ones, after a cancellation or a newer request, do nothing.</summary>
    /// <param name="problem">Null: the hour is taken.</param>
    public void Answer(Game game, long requestNo, SlotProblem? problem)
    {
        if (game.Pending is null || game.RequestNo != requestNo)
        {
            return;
        }

        if (problem is { } reason)
        {
            game.Refuse(reason);
            return;
        }

        var (old, adminId) = (game.Slot, game.PendingBy!.Value);
        game.Take();
        Log.Add(new GameLogLine(adminId, AdminActionType.SlotChanged, game.Id, $"game {game.Number}: {Text(old)} → {Text(game.Slot)}"));
    }

    public void ClearTime(Game game, Guid adminId, SlotProblem? problem = null)
    {
        if (!game.Times.Any())
        {
            return;
        }

        var old = game.Slot;
        game.Clear(problem);
        if (old is not null)
        {
            Log.Add(new GameLogLine(adminId, AdminActionType.SlotCleared, game.Id, $"game {game.Number}: {Text(old)} → -"));
        }
    }

    /// <summary>Games that would be on a day outside the championship.</summary>
    public IReadOnlyList<int> Outside() =>
        [.. _games.Where(g => g.Times.Any(t => !championship.IsDayOfPlay(t.StartsAt))).Select(g => g.Number)];

    // ---- the result ----

    /// <param name="resultNo">What the admin saw. The same result again is fine with any number: an answer was lost.</param>
    public Result SetResult(Game game, ResultForm form, int resultNo, Guid adminId, DateTimeOffset now)
    {
        // A finished championship has every result, so this is a correction.
        if (championship.Status is not (ChampionshipStatus.Running or ChampionshipStatus.Finished))
        {
            return championship.WrongStatus();
        }

        if (game.ApplicationA is not { } a || game.ApplicationB is not { } b)
        {
            return ChampionshipsErrors.TeamsUnknown;
        }

        var read = Read(game, form, _teams[a], _teams[b]);
        if (read.IsFailure)
        {
            return read.Error;
        }

        var (result, goals) = read.Value;
        if (result == game.Result && TextOf(goals) == TextOf(game.Goals))
        {
            return Result.Success();
        }

        if (resultNo != game.ResultNo)
        {
            return ChampionshipsErrors.ResultConflict;
        }

        if (result.Kind == ResultKind.Played && game.Result?.Kind != ResultKind.Played)
        {
            if (game.Pending is not null)
            {
                return ChampionshipsErrors.SlotPending;
            }

            if (!game.HasStarted(now))
            {
                return ChampionshipsErrors.GameNotStarted;
            }
        }

        var (oldResult, oldGoals) = (game.Result, TextOf(game.Goals));
        if (result.Kind == ResultKind.Technical && (game.Pending is not null || !game.HasStarted(now)))
        {
            ClearTime(game, adminId);   // nobody plays then
        }

        game.SetResult(result, goals);
        return Settle(
            game, adminId, oldResult is null ? AdminActionType.ResultEntered : AdminActionType.ResultCorrected, oldResult, oldGoals, now);
    }

    public Result RemoveResult(Game game, int resultNo, Guid adminId, DateTimeOffset now)
    {
        if (championship.Status != ChampionshipStatus.Running)
        {
            return championship.WrongStatus();
        }

        if (game.Result is not { } old)
        {
            return Result.Success();
        }

        if (resultNo != game.ResultNo)
        {
            return ChampionshipsErrors.ResultConflict;
        }

        var oldGoals = TextOf(game.Goals);
        game.SetResult(null, []);
        return Settle(game, adminId, AdminActionType.ResultRemoved, old, oldGoals, now);
    }

    // ---- the end ----

    /// <summary>Played games stay; hours that have not begun are free again.</summary>
    public Result Cancel(string reason, Guid adminId, DateTimeOffset now)
    {
        var cancelled = championship.Cancel(reason);
        if (cancelled.IsSuccess)
        {
            foreach (var game in _games.Where(g => g.Result is null && (g.Pending is not null || !g.HasStarted(now))))
            {
                ClearTime(game, adminId);
            }
        }

        return cancelled;
    }

    /// <summary>Null until the last game has a result.</summary>
    public Places? Places()
    {
        if (_games.Length == 0 || _games.Any(g => g.Result is null))
        {
            return null;
        }

        if (championship.PlaySystem == PlaySystem.League)
        {
            var table = TableOf(1);
            return new Places(_teams[table[0].TeamId].TeamId, _teams[table[1].TeamId].TeamId, _teams[table[2].TeamId].TeamId);
        }

        var (final, third) = (_games.Single(g => g.Stage == Stage.Final), _games.Single(g => g.Stage == Stage.ThirdPlace));
        return new Places(TeamIdOf(WinnerOf(final))!.Value, TeamIdOf(LoserOf(final))!.Value, TeamIdOf(WinnerOf(third))!.Value);
    }

    public IReadOnlyList<StandingsRow> TableOf(int groupNo) => Standings.Of(
        _teams.Values.Where(t => t.GroupNo == groupNo).OrderBy(t => t.DrawOrder).Select(t => t.Id),
        [.. _games.Where(g => g.GroupNo == groupNo)]);

    /// <summary>
    /// Fills the next rounds from all results and finishes the championship after the last one. A game that has begun or has a result
    /// never loses a team silently.
    /// </summary>
    private Result Settle(
        Game changed, Guid adminId, AdminActionType action, GameResult? oldResult, string oldGoals, DateTimeOffset now)
    {
        var refused = Fill(now);
        if (refused.Count > 0)
        {
            return ChampionshipsErrors.NextGamePlayed(refused);
        }

        var goals = TextOf(changed.Goals);
        Log.Add(new GameLogLine(
            adminId,
            action,
            changed.Id,
            $"game {changed.Number}: {oldResult?.ToString() ?? "-"} → {changed.Result?.ToString() ?? "-"}"
            + (goals == oldGoals ? string.Empty : $"\ngoals: {oldGoals} → {goals}")));
        if (Places() is { } places && championship.Finish(places))
        {
            Log.Add(new GameLogLine(adminId, AdminActionType.Finished, changed.Id, $"game {changed.Number} was the last one"));
        }

        return Result.Success();
    }

    /// <returns>Games that would get another team though they have begun or have a result.</returns>
    private List<int> Fill(DateTimeOffset now)
    {
        var refused = new List<int>();
        foreach (var game in _games.Where(g => g.Stage != Stage.Group))   // by number, so the games before it are filled already
        {
            var (a, b) = (Resolve(game.FromA, game.ApplicationA), Resolve(game.FromB, game.ApplicationB));
            if ((a, b) == (game.ApplicationA, game.ApplicationB))
            {
                continue;
            }

            if (game.Result is not null || game.HasStarted(now))
            {
                refused.Add(game.Number);
            }

            game.SetTeams(a, b);
        }

        return refused;
    }

    private Guid? Resolve(string? from, Guid? fixedTeam)
    {
        if (from is null)
        {
            return fixedTeam;
        }

        if (from[0] is 'W' or 'L')
        {
            var before = _games.Single(g => g.Number == NumberIn(from));
            return from[0] == 'W' ? WinnerOf(before) : LoserOf(before);
        }

        var groupNo = GroupIn(from);
        return _games.Any(g => g.GroupNo == groupNo && g.Result is null) ? null : TableOf(groupNo)[NumberIn(from) - 1].TeamId;
    }

    /// <summary>Everything that must be over before this game: whoever comes from there cannot be on two fields.</summary>
    private HashSet<Game> Earlier(Game game)
    {
        var earlier = new HashSet<Game>();
        foreach (var from in new[] { game.FromA, game.FromB }.OfType<string>())
        {
            if (from[0] is 'W' or 'L')
            {
                var before = _games.Single(g => g.Number == NumberIn(from));
                earlier.Add(before);
                earlier.UnionWith(Earlier(before));
            }
            else
            {
                earlier.UnionWith(_games.Where(g => g.GroupNo == GroupIn(from)));
            }
        }

        return earlier;
    }

    private static int NumberIn(string from) => int.Parse(from.AsSpan(1), CultureInfo.InvariantCulture);

    private static int GroupIn(string from) => from[0] - 'A' + 1;

    private static Guid? WinnerOf(Game game) => game.Result?.Winner is { } side ? game.TeamOf(side) : null;

    private static Guid? LoserOf(Game game) => game.Result?.Winner is { } side ? game.TeamOf(side == Side.A ? Side.B : Side.A) : null;

    private Error? CheckPlannable(Game game) =>
        championship.Status is not (ChampionshipStatus.Closed or ChampionshipStatus.Running) ? championship.WrongStatus()
        : game.Result is not null ? ChampionshipsErrors.HasResult
        : null;

    private static Result<(GameResult Result, List<Goal> Goals)> Read(Game game, ResultForm form, Application a, Application b)
    {
        if (form.Kind == ResultKind.Technical)
        {
            return form.LoserTeamId == a.TeamId ? (GameResult.TechnicalDefeat(Side.A), new List<Goal>())
                : form.LoserTeamId == b.TeamId ? (GameResult.TechnicalDefeat(Side.B), new List<Goal>())
                : ChampionshipsErrors.LoserNotHere;
        }

        var (scoreA, scoreB) = (form.ScoreA!.Value, form.ScoreB!.Value);
        var hasPenalties = form.PenaltiesA is not null || form.PenaltiesB is not null;
        if (game.Stage == Stage.Group || scoreA != scoreB)
        {
            if (hasPenalties)
            {
                return ChampionshipsErrors.PenaltiesNotAllowed;
            }
        }
        else if (form.PenaltiesA is null || form.PenaltiesB is null || form.PenaltiesA == form.PenaltiesB)
        {
            return ChampionshipsErrors.PenaltiesNeeded;
        }

        var goals = form.Goals.Select(g => new Goal
        {
            GameId = game.Id,
            ApplicationId = a.Squad.Any(p => p.PlayerId == g.PlayerId) ? a.Id : b.Squad.Any(p => p.PlayerId == g.PlayerId) ? b.Id : Guid.Empty,
            PlayerId = g.PlayerId,
            Count = g.Count,
        }).ToList();
        Guid[] wrong =
        [
            .. goals.GroupBy(g => g.ApplicationId)
                .Where(g => g.Key == Guid.Empty || g.Sum(p => p.Count) > (g.Key == a.Id ? scoreA : scoreB))
                .SelectMany(g => g).Select(g => g.PlayerId),
        ];
        return wrong.Length > 0
            ? ChampionshipsErrors.GoalsNotFit(wrong)
            : (new GameResult(ResultKind.Played, scoreA, scoreB, form.PenaltiesA, form.PenaltiesB), goals);
    }

    private static string Text(GameSlot? slot) => slot is null
        ? "-"
        : $"{BakuTime.Local(slot.StartsAt).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} {slot.ComplexName}, {slot.FieldName}";

    private static string TextOf(IReadOnlyCollection<Goal> goals) =>
        goals.Count == 0 ? "-" : string.Join(", ", goals.OrderBy(g => g.PlayerId).Select(g => $"{g.PlayerId} × {g.Count}"));
}
