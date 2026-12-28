using Championships.Domain;
using SharedKernel;
using Shouldly;
using Teams.Contracts;

namespace Championships.UnitTests;

public sealed class TournamentTests
{
    private const int SquadSize = 5;

    private static readonly DateTimeOffset Published = new(2041, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FirstDay = new(2041, 1, 20, 20, 0, 0, TimeSpan.Zero);   // midnight in Baku
    private static readonly Guid Admin = Guid.NewGuid();

    private DateTimeOffset _now = FirstDay.AddHours(1);
    private List<Application> _applications = [];

    private static Guid TeamId(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    private static int NumberOf(Guid id) => int.Parse(id.ToString()[24..]);

    /// <summary>Running, with all games. Team 1 is the strongest.</summary>
    private Tournament Start(PlaySystem system, int places, int teams)
    {
        var day = new DateOnly(2041, 1, 21);
        var championship = Championship.Create(Guid.NewGuid(), Admin, new ChampionshipForm(
            "a", "b", "c", "5x5", system, places, day, day.AddDays(300), day.AddDays(-5), SquadSize, [Guid.NewGuid()],
            false, null, null, null, null, null), Published);
        championship.Publish(championship.Version, Published).IsSuccess.ShouldBeTrue();
        var applications = _applications = Enumerable.Range(1, teams).Select(i =>
        {
            var application = Application.Create(
                Guid.NewGuid(), championship, TeamId(i), Guid.NewGuid(), Enumerable.Range(0, SquadSize).Select(_ => Guid.NewGuid()), Published);
            application.Approve(Admin, i, Published);
            return application;
        }).ToList();
        championship.Close(Published.AddDays(1));
        var cards = Enumerable.Range(1, teams).ToDictionary(
            TeamId, i => new TeamCard(TeamId(i), $"T{i}", Guid.NewGuid(), 2000 - i, false, 2000 - i, []));
        GroupPlan.Form(championship, applications, cards, Published.AddDays(2)).IsSuccess.ShouldBeTrue();
        championship.Advance(_now);
        championship.Status.ShouldBe(ChampionshipStatus.Running);
        return new Tournament(championship, applications, [.. Tournament.CreateGames(championship, applications)]);
    }

    private static Game G(Tournament t, int number) => t.Games[number - 1];

    private static GameSlot Slot(DateTimeOffset at) => new(Guid.NewGuid(), "№1", "Arena", at, at.AddHours(1));

    /// <summary>Gives a game an hour of its own after everything planned so far.</summary>
    private void Schedule(Tournament t, Game game)
    {
        var last = t.Games.SelectMany(g => g.Times).Select(s => s.EndsAt).Append(_now.AddHours(1)).Max();
        t.Plan(game, Slot(last), Admin, _now).IsSuccess.ShouldBeTrue();
        t.Answer(game, game.RequestNo, null);
    }

    private static ResultForm Played(int a, int b, int? penaltiesA = null, int? penaltiesB = null, params (Guid, int)[] goals) =>
        new(ResultKind.Played, a, b, penaltiesA, penaltiesB, goals, null);

    private static ResultForm Defeat(Guid loser) => new(ResultKind.Technical, null, null, null, null, [], loser);

    private Result Enter(Tournament t, int number, ResultForm form) => t.SetResult(G(t, number), form, G(t, number).ResultNo, Admin, _now);

    /// <summary>Schedules the game and enters the score when it is over.</summary>
    private void Play(Tournament t, int number, int a, int b, int? penaltiesA = null, int? penaltiesB = null)
    {
        Schedule(t, G(t, number));
        _now = G(t, number).Slot!.EndsAt;
        Enter(t, number, Played(a, b, penaltiesA, penaltiesB)).IsSuccess.ShouldBeTrue();
    }

    /// <summary>The stronger team wins every game with one goal more.</summary>
    private void PlayAll(Tournament t, int to = int.MaxValue)
    {
        foreach (var game in t.Games.Where(g => g.Result is null && g.Number <= to))
        {
            var strongerIsA = NumberOf(t.TeamIdOf(game.ApplicationA)!.Value) < NumberOf(t.TeamIdOf(game.ApplicationB)!.Value);
            Play(t, game.Number, strongerIsA ? 1 : 0, strongerIsA ? 0 : 1);
        }
    }

    private static string Teams(Tournament t, int number) =>
        $"{Name(t, G(t, number).ApplicationA)}-{Name(t, G(t, number).ApplicationB)}";

    private static string Name(Tournament t, Guid? application) => t.TeamIdOf(application) is { } id ? NumberOf(id).ToString() : "?";

    private static string Code(Result result) => result.IsSuccess ? "OK" : result.Error.Code.Split('.')[1];

    // ---- to the end ----

    [Fact]
    public void Every_size_and_system_should_be_played_to_the_end()
    {
        (PlaySystem System, int Places, int From)[] all =
        [
            (PlaySystem.PlayOff, 32, 4), (PlaySystem.GroupsPlayOff, 8, 6), (PlaySystem.GroupsPlayOff, 16, 6), (PlaySystem.GroupsPlayOff, 32, 6),
        ];
        foreach (var (system, places, from) in all)
        {
            for (var teams = from; teams <= places; teams++)
            {
                _now = FirstDay.AddHours(1);
                var t = Start(system, places, teams);

                PlayAll(t);

                t.Championship.Status.ShouldBe(ChampionshipStatus.Finished, $"{system} {places} {teams}");
                NumberOf(t.Championship.WinnerTeamId!.Value).ShouldBe(1);
                NumberOf(t.Championship.SecondTeamId!.Value).ShouldBe(2, $"{system} {places} {teams}");
                t.Championship.ThirdTeamId.ShouldNotBeNull();
                t.Log.Count(l => l.Action == AdminActionType.Finished).ShouldBe(1);
            }
        }
    }

    [Fact]
    public void A_league_should_be_won_by_the_table()
    {
        var t = Start(PlaySystem.League, 8, 4);
        PlayAll(t, to: 5);
        t.Championship.Status.ShouldBe(ChampionshipStatus.Running);
        t.Championship.WinnerTeamId.ShouldBeNull();

        PlayAll(t);

        (t.Championship.WinnerTeamId, t.Championship.SecondTeamId, t.Championship.ThirdTeamId).ShouldBe((TeamId(1), TeamId(2), TeamId(3)));
    }

    // ---- the table ----

    [Fact]
    public void The_table_should_count_points_then_the_difference_then_goals_then_the_draw()
    {
        var t = Start(PlaySystem.League, 8, 4);
        t.TableOf(1).Select(r => Name(t, r.TeamId)).ShouldBe(["1", "2", "3", "4"]);   // nothing is played: the order of the draw

        // 1-4, 2-3, 1-3, 4-2, 1-2, 3-4
        t.Games.Select(g => Teams(t, g.Number)).ShouldBe(["1-4", "2-3", "1-3", "4-2", "1-2", "3-4"]);
        Play(t, 1, 0, 1);   // 4: 3 points, +1
        Play(t, 2, 3, 1);   // 2: 3 points, +2
        Table(t).ShouldBe(["2 3 2 3", "4 3 1 1", "1 0 -1 0", "3 0 -2 1"]);

        Play(t, 3, 2, 1);   // 1: 3 points, 0, two goals
        Play(t, 4, 1, 1);
        Table(t).ShouldBe(["2 4 2 4", "4 4 1 2", "1 3 0 2", "3 0 -3 2"]);

        Play(t, 5, 2, 0);   // 1: 6 points, +2, 4 goals; 2: 4 points, 0
        Enter(t, 6, Defeat(TeamId(3))).IsSuccess.ShouldBeTrue();
        Table(t).ShouldBe(["4 7 4 5", "1 6 2 4", "2 4 0 4", "3 0 -6 2"]);
    }

    [Fact]
    public void Equal_teams_should_stay_in_the_order_of_the_draw()
    {
        var t = Start(PlaySystem.League, 8, 4);
        foreach (var number in Enumerable.Range(1, 6))
        {
            Play(t, number, 1, 1);
        }

        t.TableOf(1).Select(r => Name(t, r.TeamId)).ShouldBe(["1", "2", "3", "4"]);
        t.Championship.WinnerTeamId.ShouldBe(TeamId(1));
    }

    [Fact]
    public void More_goals_should_decide_when_points_and_the_difference_are_equal()
    {
        var t = Start(PlaySystem.League, 8, 4);
        Play(t, 1, 1, 0);   // 1 beats 4
        Play(t, 2, 1, 2);   // 3 beats 2, with more goals than 1

        t.TableOf(1).Select(r => Name(t, r.TeamId)).ShouldBe(["3", "1", "2", "4"]);
    }

    private static string[] Table(Tournament t) =>
        [.. t.TableOf(1).Select(r => $"{Name(t, r.TeamId)} {r.Points} {r.GoalDifference} {r.GoalsFor}")];

    // ---- the bracket and corrections ----

    [Fact]
    public void A_group_should_fill_the_bracket_with_its_last_game()
    {
        var t = Start(PlaySystem.GroupsPlayOff, 8, 8);
        foreach (var game in t.Games.Where(g => g.GroupNo == 1).ToList())
        {
            Teams(t, 13).ShouldBe("?-?");
            Play(t, game.Number, 1, 1);
        }

        (Teams(t, 13), Teams(t, 14)).ShouldBe(("1-?", "?-4"));
    }

    [Fact]
    public void Penalties_should_send_the_winner_on_and_the_loser_to_the_third_place()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        Schedule(t, G(t, 1));
        _now = G(t, 1).Slot!.StartsAt;
        Code(Enter(t, 1, Played(2, 2))).ShouldBe("PenaltiesNeeded");
        Code(Enter(t, 1, Played(2, 2, 4))).ShouldBe("PenaltiesNeeded");
        Code(Enter(t, 1, Played(2, 2, 4, 4))).ShouldBe("PenaltiesNeeded");
        Code(Enter(t, 1, Played(2, 1, 4, 3))).ShouldBe("PenaltiesNotAllowed");
        Code(Enter(t, 1, Played(2, 2, 3, 4))).ShouldBe("OK");

        (Teams(t, 3), Teams(t, 4)).ShouldBe(("1-?", "4-?"));
    }

    [Fact]
    public void Penalties_should_not_be_allowed_in_a_group()
    {
        var t = Start(PlaySystem.League, 8, 4);
        Schedule(t, G(t, 1));
        _now = G(t, 1).Slot!.StartsAt;

        Code(Enter(t, 1, Played(2, 2, 4, 3))).ShouldBe("PenaltiesNotAllowed");
    }

    [Fact]
    public void A_correction_that_changes_no_team_should_always_be_possible()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        PlayAll(t);

        Code(Enter(t, 1, Played(5, 1))).ShouldBe("OK");

        t.Championship.Status.ShouldBe(ChampionshipStatus.Finished);
        t.Log.Count(l => l.Action == AdminActionType.Finished).ShouldBe(1);
        t.Log[^1].ShouldBe(new GameLogLine(Admin, AdminActionType.ResultCorrected, G(t, 1).Id, "game 1: 1:0 → 5:1"));
    }

    [Fact]
    public void A_correction_should_swap_teams_that_have_not_played_and_keep_the_time()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        Play(t, 1, 1, 0);
        Schedule(t, G(t, 4));
        var slot = G(t, 4).Slot;

        Code(Enter(t, 1, Played(1, 2))).ShouldBe("OK");

        (Teams(t, 3), Teams(t, 4)).ShouldBe(("1-?", "4-?"));
        G(t, 4).Slot.ShouldBe(slot);
    }

    [Fact]
    public void A_correction_should_be_refused_when_the_next_game_has_begun_or_has_a_result()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        Play(t, 1, 1, 0);
        Play(t, 2, 1, 0);
        Schedule(t, G(t, 3));
        _now = G(t, 3).Slot!.StartsAt;   // it is being played

        var refused = Enter(t, 1, Played(0, 1));

        Code(refused).ShouldBe("NextGamePlayed");
        ((IReadOnlyList<int>)refused.Error.Details!["games"]!).ShouldBe([3]);
    }

    [Fact]
    public void A_correction_of_the_final_should_change_the_winner()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        PlayAll(t);

        Code(Enter(t, 4, Played(1, 1, 2, 3))).ShouldBe("OK");

        (t.Championship.WinnerTeamId, t.Championship.SecondTeamId).ShouldBe((TeamId(2), TeamId(1)));
        Code(t.RemoveResult(G(t, 4), G(t, 4).ResultNo, Admin, _now)).ShouldBe("WrongStatus");
    }

    [Fact]
    public void A_removed_result_should_empty_the_bracket_again()
    {
        var t = Start(PlaySystem.GroupsPlayOff, 8, 8);
        PlayAll(t, to: 12);
        Teams(t, 13).ShouldBe("1-3");

        Code(t.RemoveResult(G(t, 1), G(t, 1).ResultNo, Admin, _now)).ShouldBe("OK");
        (Teams(t, 13), Teams(t, 14)).ShouldBe(("?-3", "2-?"));

        Enter(t, 1, Played(1, 0)).IsSuccess.ShouldBeTrue();
        Play(t, 13, 1, 0);
        Code(t.RemoveResult(G(t, 1), G(t, 1).ResultNo, Admin, _now)).ShouldBe("NextGamePlayed");
    }

    // ---- results ----

    [Fact]
    public void A_score_should_wait_for_the_start()
    {
        var t = Start(PlaySystem.League, 8, 4);
        Code(Enter(t, 1, Played(1, 0))).ShouldBe("GameNotStarted");   // no time
        Schedule(t, G(t, 1));
        _now = G(t, 1).Slot!.StartsAt.AddSeconds(-1);
        Code(Enter(t, 1, Played(1, 0))).ShouldBe("GameNotStarted");
        _now = _now.AddSeconds(1);
        G(t, 1).IsLive(_now).ShouldBeTrue();

        Code(Enter(t, 1, Played(1, 0))).ShouldBe("OK");
        G(t, 1).IsLive(_now).ShouldBeFalse();
    }

    [Fact]
    public void Goals_should_fit_the_squads_and_the_score()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        var (a, b) = (_applications[0].Squad, _applications[3].Squad);   // game 1 is 1-4
        var (first, second, other) = (a[0].PlayerId, a[1].PlayerId, b[0].PlayerId);
        Schedule(t, G(t, 1));
        _now = G(t, 1).Slot!.EndsAt;

        Code(Enter(t, 1, Played(2, 1, goals: [(first, 2), (second, 1)]))).ShouldBe("GoalsNotFit");
        Code(Enter(t, 1, Played(2, 1, goals: [(other, 2)]))).ShouldBe("GoalsNotFit");
        Code(Enter(t, 1, Played(2, 1, goals: [(Guid.NewGuid(), 1)]))).ShouldBe("GoalsNotFit");
        Code(Enter(t, 1, Played(2, 0, goals: [(first, 1)]))).ShouldBe("OK");   // an own goal, or nobody knows
        t.Log[^1].Details.ShouldBe($"game 1: - → 2:0\ngoals: - → {first} × 1");
    }

    [Fact]
    public void The_same_result_again_should_change_nothing_and_an_old_number_should_lose()
    {
        var t = Start(PlaySystem.League, 8, 4);
        Play(t, 1, 1, 0);
        var (number, lines) = (G(t, 1).ResultNo, t.Log.Count);

        Code(t.SetResult(G(t, 1), Played(1, 0), 0, Admin, _now)).ShouldBe("OK");
        Code(t.SetResult(G(t, 1), Played(1, 1), 0, Admin, _now)).ShouldBe("ResultConflict");
        Code(t.RemoveResult(G(t, 1), 0, Admin, _now)).ShouldBe("ResultConflict");

        (G(t, 1).ResultNo, t.Log.Count).ShouldBe((number, lines));
    }

    [Fact]
    public void A_technical_defeat_should_not_wait_and_free_an_hour_that_has_not_come()
    {
        var t = Start(PlaySystem.PlayOff, 4, 4);
        Schedule(t, G(t, 1));
        Code(Enter(t, 1, Defeat(TeamId(3)))).ShouldBe("LoserTeamId");

        Code(Enter(t, 1, Defeat(TeamId(1)))).ShouldBe("OK");

        G(t, 1).Slot.ShouldBeNull();
        G(t, 1).Result!.ToString().ShouldBe("0:3 technical");
        Teams(t, 4).ShouldBe("4-?");
        Code(Enter(t, 1, Played(1, 0))).ShouldBe("GameNotStarted");   // nobody has played
        Code(Enter(t, 4, Defeat(TeamId(4)))).ShouldBe("TeamsUnknown");
    }

    // ---- times ----

    [Fact]
    public void A_play_off_game_should_be_between_the_games_around_it()
    {
        var t = Start(PlaySystem.GroupsPlayOff, 8, 8);
        Schedule(t, G(t, 1));
        var end = G(t, 1).Slot!.EndsAt;

        var early = t.Plan(G(t, 13), Slot(end.AddMinutes(-30)), Admin, _now);
        Code(early).ShouldBe("WrongOrder");
        ((IReadOnlyList<int>)early.Error.Details!["games"]!).ShouldBe([1]);
        Code(t.Plan(G(t, 16), Slot(end.AddMinutes(-30)), Admin, _now)).ShouldBe("WrongOrder");   // two rounds later
        Code(t.Plan(G(t, 13), Slot(end), Admin, _now)).ShouldBe("OK");
        Code(t.Plan(G(t, 2), Slot(end), Admin, _now)).ShouldBe("WrongOrder");   // the other way round
        Code(t.Plan(G(t, 3), Slot(end), Admin, _now)).ShouldBe("WrongOrder");   // group B, the second team goes to 13 as well
    }

    [Fact]
    public void One_change_should_be_done_at_a_time_and_a_late_answer_should_do_nothing()
    {
        var t = Start(PlaySystem.League, 8, 4);
        var (game, at) = (G(t, 1), _now.AddHours(3));
        var first = Slot(at);
        t.Plan(game, first, Admin, _now);
        Code(t.Plan(game, first, Admin, _now)).ShouldBe("OK");
        game.RequestNo.ShouldBe(1);
        Code(t.Plan(game, Slot(at), Admin, _now)).ShouldBe("SlotPending");
        t.Clear(game, Admin);
        t.Log.ShouldBeEmpty();   // it never had this hour

        t.Answer(game, 1, null);
        game.Slot.ShouldBeNull();

        // Asked again: the answers to the first request are still on their way.
        t.Plan(game, first, Admin, _now);
        t.Answer(game, 1, SlotProblem.SlotTaken);
        t.Answer(game, 1, null);
        (game.Slot, game.Pending, game.SlotProblem).ShouldBe((null, first, null));

        t.Answer(game, 3, null);
        t.Answer(game, 3, SlotProblem.SlotTaken);
        (game.Slot, game.SlotProblem).ShouldBe((first, null));
        t.Log.ShouldHaveSingleItem().Details.ShouldBe("game 1: - → 2041-01-21 04:00 Arena, №1");

        t.Plan(game, Slot(at.AddHours(1)), Admin, _now);
        t.Answer(game, 4, SlotProblem.SlotTaken);
        (game.Slot, game.Pending, game.SlotProblem).ShouldBe((first, null, SlotProblem.SlotTaken));
        t.Log.Count.ShouldBe(1);
    }

    [Fact]
    public void A_team_should_not_be_in_two_games_at_once()
    {
        var t = Start(PlaySystem.League, 8, 4);   // 1-4, 2-3, 1-3
        var at = _now.AddHours(3);
        t.Plan(G(t, 1), Slot(at), Admin, _now);   // only asked for, and it counts

        var busy = t.Plan(G(t, 3), Slot(at.AddMinutes(30)), Admin, _now);

        Code(busy).ShouldBe("TeamBusy");
        ((IReadOnlyList<Guid>)busy.Error.Details!["teams"]!).ShouldBe([TeamId(1)]);
        Code(t.Plan(G(t, 2), Slot(at), Admin, _now)).ShouldBe("OK");
        Code(t.Plan(G(t, 3), Slot(at.AddHours(1)), Admin, _now)).ShouldBe("OK");
    }

    [Fact]
    public void A_time_should_be_on_a_day_of_the_championship_and_ahead()
    {
        var t = Start(PlaySystem.League, 8, 4);

        Code(t.Plan(G(t, 1), Slot(_now), Admin, _now)).ShouldBe("InvalidStart");
        Code(t.Plan(G(t, 1), Slot(FirstDay.AddDays(301)), Admin, _now)).ShouldBe("OutsideDays");
        Code(t.Plan(G(t, 1), Slot(FirstDay.AddDays(301).AddHours(-1)), Admin, _now)).ShouldBe("OK");
    }

    [Fact]
    public void A_cancellation_should_free_only_what_has_not_begun()
    {
        var t = Start(PlaySystem.League, 8, 4);
        Play(t, 1, 1, 0);
        Schedule(t, G(t, 2));
        Schedule(t, G(t, 3));
        t.Plan(G(t, 4), Slot(G(t, 3).Slot!.EndsAt), Admin, _now);
        _now = G(t, 2).Slot!.StartsAt;

        t.Cancel("Yağış", Admin, _now).IsSuccess.ShouldBeTrue();

        t.Games.Select(g => g.Slot is not null).ShouldBe([true, true, false, false, false, false]);
        t.Games.ShouldAllBe(g => g.Pending == null);
        t.Log.Count(l => l.Action == AdminActionType.SlotCleared).ShouldBe(1);
    }
}
