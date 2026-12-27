using Access.Contracts;
using Matches.Domain;
using NetTopologySuite.Geometries;
using Settings.Contracts;
using Shouldly;

namespace Matches.UnitTests;

/// <summary>Rules F42 to F48 with the default waiting times of 24 h.</summary>
public sealed class ResultSheetTests
{
    private static readonly DateTimeOffset Start = new(2030, 6, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);
    private static readonly PlatformSettings Platform = new(24, 2, 10, 60, 30, 24, 72, 3);

    private readonly List<MatchEntry> _entries = [];
    private readonly List<Guid> _a = [];
    private readonly List<Guid> _b = [];

    // ---- who sends the score ----

    [Fact]
    public void The_captain_should_send_the_score_or_who_joined_first_of_those_who_entered()
    {
        var sheet = SheetOf(3);
        sheet.ScorerOf(Side.A).ShouldBeNull();

        Enter(_a[2]);
        sheet.ScorerOf(Side.A).ShouldBe(_a[2]);
        Enter(_a[1], "Manual");
        sheet.ScorerOf(Side.A).ShouldBe(_a[1], "joined before the other one; by hand counts too");
        Enter(_a[0]);
        sheet.ScorerOf(Side.A).ShouldBe(_a[0], "an entry of the captain that came later");
        sheet.ScorerOf(Side.B).ShouldBeNull();
    }

    [Fact]
    public void A_score_should_be_refused_with_the_reason()
    {
        var sheet = SheetOf(2);
        sheet.CheckScore(_a[0], End.AddTicks(-1)).ShouldBe(MatchesErrors.NotOver);
        sheet.CheckScore(_a[0], End).ShouldBe(MatchesErrors.NobodyEntered);
        sheet.CheckScore(Guid.NewGuid(), End).ShouldBe(MatchesErrors.MatchNotFound);
        Enter(_b[0]);
        sheet.CheckScore(_a[0], End).ShouldBe(MatchesErrors.NotScorer);
        sheet.CheckScore(_b[1], End).ShouldBe(MatchesErrors.NotScorer);
        sheet.CheckScore(_b[0], End.AddHours(72)).ShouldBe(MatchesErrors.ScoreClosed);
        sheet.CheckScore(_b[0], End.AddHours(72).AddTicks(-1)).ShouldBeNull();

        SheetOf(2, split: false).CheckScore(_a[0], End).ShouldBe(MatchesErrors.NoSides);
    }

    // ---- two captains ----

    [Fact]
    public void The_same_scores_should_be_accepted_and_wait_24_hours()
    {
        var sheet = Entered(2);
        sheet.SendScore(_a[0], new Score(5, 3), End.AddMinutes(1)).IsSuccess.ShouldBeTrue();
        (sheet.Result.Status, sheet.Result.AnswerUntil, sheet.Result.Score).ShouldBe(
            (ResultStatus.OneSubmitted, End.AddMinutes(1).AddHours(24), null));

        var now = End.AddHours(2);
        sheet.SendScore(_b[0], new Score(5, 3), now).IsSuccess.ShouldBeTrue();

        (sheet.Result.Status, sheet.Result.Source, sheet.Result.Score).ShouldBe(
            (ResultStatus.Accepted, ResultSource.Agreed, new Score(5, 3)));
        (sheet.Result.DisputeUntil, sheet.Result.RatingAt).ShouldBe((now.AddHours(24), now.AddHours(24)));
        sheet.Deadlines.ShouldBe(
            [(ResultDeadline.ScoreTimeout, End.AddMinutes(1).AddHours(24)), (ResultDeadline.ResultFinal, now.AddHours(24))]);
    }

    [Fact]
    public void Different_scores_should_open_a_dispute_with_side_A_first()
    {
        var sheet = Entered(2);
        sheet.SendScore(_b[0], new Score(4, 4), End);
        sheet.SendScore(_a[0], new Score(5, 3), End.AddHours(1));

        sheet.Result.Status.ShouldBe(ResultStatus.Disputed);
        var dispute = sheet.Disputes.ShouldHaveSingleItem();
        (dispute.Kind, dispute.OpenedBy, dispute.DueAt).ShouldBe((DisputeKind.Score, _a[0], End.AddHours(49)));
        (dispute.FirstPlayerId, dispute.FirstScore).ShouldBe((_a[0], new Score(5, 3)));
        (dispute.SecondPlayerId, dispute.SecondScore).ShouldBe((_b[0], new Score(4, 4)));
        sheet.Pass(ResultDeadline.ResultFinal, End.AddDays(9));
        sheet.IsFinalizedNow.ShouldBeFalse();
    }

    [Fact]
    public void A_side_should_have_one_score()
    {
        var sheet = Entered(2);
        sheet.SendScore(_a[0], new Score(5, 3), End);

        sheet.SendScore(_a[0], new Score(5, 3), End.AddHours(1)).IsSuccess.ShouldBeTrue();
        sheet.SendScore(_a[0], new Score(6, 3), End.AddHours(1)).Error.ShouldBe(MatchesErrors.ScoreAlreadySent);
        sheet.SendScore(_a[1], new Score(5, 3), End.AddHours(1)).Error.ShouldBe(MatchesErrors.ScoreAlreadySent);
        sheet.Reports.Count.ShouldBe(1);
        sheet.Result.Status.ShouldBe(ResultStatus.OneSubmitted);
    }

    // ---- deadlines ----

    [Fact]
    public void A_silent_second_captain_should_let_the_first_score_stand()
    {
        var sheet = Entered(2);
        sheet.SendScore(_b[0], new Score(2, 7), End.AddHours(1));
        var until = End.AddHours(25);

        sheet.Pass(ResultDeadline.ScoreTimeout, until.AddTicks(-1));
        sheet.Result.Status.ShouldBe(ResultStatus.OneSubmitted);
        sheet.CheckScore(_a[0], until).ShouldBe(MatchesErrors.ScoreClosed, "the time the player sees is over, the timer comes a minute later");
        sheet.Pass(ResultDeadline.NoResult, End.AddHours(80));
        sheet.Result.Status.ShouldBe(ResultStatus.OneSubmitted, "there is a score");
        sheet.Pass(ResultDeadline.ScoreTimeout, until);

        (sheet.Result.Source, sheet.Result.Score, sheet.Result.RatingAt).ShouldBe((ResultSource.Timeout, new Score(2, 7), until.AddHours(24)));
    }

    [Fact]
    public void Without_a_score_there_should_be_no_result_and_nothing_to_wait_for()
    {
        var sheet = Entered(2);
        sheet.Pass(ResultDeadline.NoResult, End.AddHours(72).AddTicks(-1));
        sheet.Result.Status.ShouldBe(ResultStatus.AwaitingScores);

        sheet.Pass(ResultDeadline.NoResult, End.AddHours(72));

        (sheet.Result.Status, sheet.Result.Source, sheet.Result.Score, sheet.IsFinalizedNow).ShouldBe(
            (ResultStatus.Final, ResultSource.NoResult, null, true));
    }

    [Fact]
    public void The_result_should_be_final_once_and_not_before_its_time()
    {
        var sheet = Entered(1);
        sheet.SendScore(_a[0], new Score(1, 0), End);
        sheet.SendScore(_b[0], new Score(1, 0), End);

        sheet.Pass(ResultDeadline.ResultFinal, End.AddHours(24).AddTicks(-1));
        sheet.IsFinalizedNow.ShouldBeFalse();
        sheet.Pass(ResultDeadline.ResultFinal, End.AddHours(24));
        (sheet.IsFinalizedNow, sheet.Result.FinalizedAt).ShouldBe((true, End.AddHours(24)));

        var saved = new ResultSheet(sheet.Lobby, sheet.Result, sheet.Reports, sheet.Disputes, [], sheet.Attendance, new MatchesOptions());
        saved.Pass(ResultDeadline.ResultFinal, End.AddHours(25));
        saved.IsFinalizedNow.ShouldBeFalse();
    }

    // ---- disputes ----

    [Fact]
    public void A_player_should_dispute_an_agreed_score_once_and_in_24_hours()
    {
        var sheet = Agreed();
        var until = End.AddHours(24);
        sheet.OpenDispute(_b[1], new Score(5, 3), "why", End.AddHours(1)).Error.ShouldBe(MatchesErrors.SameScore);
        sheet.CheckDispute(_b[1], until).ShouldBe(MatchesErrors.DisputeClosed);

        var dispute = sheet.OpenDispute(_b[1], new Score(5, 4), "4 goals", until.AddTicks(-1)).Value;

        (sheet.Result.Status, sheet.Result.Score).ShouldBe((ResultStatus.Disputed, null));
        (dispute.FirstPlayerId, dispute.FirstScore, dispute.FirstText).ShouldBe((_a[0], new Score(5, 3), null));
        (dispute.SecondPlayerId, dispute.SecondScore, dispute.SecondText).ShouldBe((_b[1], new Score(5, 4), "4 goals"));
        sheet.OpenDispute(_b[1], new Score(5, 4), "4 goals", until).Value.ShouldBeSameAs(dispute);
        sheet.OpenDispute(_a[1], new Score(1, 0), "other", End.AddHours(2)).Error.ShouldBe(MatchesErrors.DisputeExists);

        sheet.Decide(dispute, DisputeDecision.ScoreB, Guid.NewGuid(), "video", End.AddHours(30));
        (sheet.Result.Status, sheet.Result.Source, sheet.Result.Score).ShouldBe((ResultStatus.Final, ResultSource.Admin, new Score(5, 4)));
        sheet.CheckDispute(_a[1], End.AddHours(31)).ShouldBe(MatchesErrors.DisputeExists);
    }

    [Fact]
    public void Only_a_player_who_entered_should_open_a_dispute()
    {
        var sheet = SheetOf(2);
        Enter(_a[0]);
        Enter(_b[0]);

        sheet.CheckReport(_a[0], End.AddTicks(-1)).ShouldBe(MatchesErrors.NotOver);
        sheet.CheckDispute(_a[1], End).ShouldBe(MatchesErrors.NotEntered);
        sheet.CheckReport(Guid.NewGuid(), End).ShouldBe(MatchesErrors.MatchNotFound);
        sheet.CheckDispute(_a[0], End).ShouldBe(MatchesErrors.DisputeClosed, "there is no score yet");
        sheet.Report(_a[0], _a[0], "me", End).Error.ShouldBe(MatchesErrors.OwnReport);
        sheet.Report(_a[0], _b[1], "not in", End).Error.ShouldBe(MatchesErrors.PlayerNotInMatch);
        sheet.Report(_a[0], _b[0], "not him", End).IsSuccess.ShouldBeTrue();
        sheet.Report(_b[0], _a[0], "not him", End).IsSuccess.ShouldBeTrue();
        sheet.Report(_a[0], _b[0], "again", End).Error.ShouldBe(MatchesErrors.DisputeExists);
    }

    [Fact]
    public void An_open_dispute_about_a_person_should_hold_the_rating_back()
    {
        var sheet = Agreed();
        var dispute = sheet.Report(_a[1], _b[1], "not that person", End.AddHours(23)).Value;
        sheet.Pass(ResultDeadline.ResultFinal, End.AddHours(24));
        sheet.Result.Status.ShouldBe(ResultStatus.Accepted);

        sheet.Decide(dispute, DisputeDecision.ScoreA, Guid.NewGuid(), "no", End.AddHours(25)).Error.ShouldBe(MatchesErrors.WrongDecision);
        sheet.Decide(dispute, DisputeDecision.Rejected, _a[0], "own", End.AddHours(25)).Error.ShouldBe(MatchesErrors.OwnMatch);
        sheet.Decide(dispute, DisputeDecision.Rejected, Guid.NewGuid(), "it was", End.AddHours(25)).IsSuccess.ShouldBeTrue();

        (sheet.IsFinalizedNow, sheet.Result.Score, sheet.Result.Source).ShouldBe((true, new Score(5, 3), ResultSource.Agreed));
        sheet.Decide(dispute, DisputeDecision.NoResult, Guid.NewGuid(), "no", End.AddHours(26)).Error.ShouldBe(MatchesErrors.DisputeDecided);
        sheet.CheckReport(_a[1], End.AddHours(26)).ShouldBe(MatchesErrors.DisputeClosed);
    }

    [Fact]
    public void No_result_should_close_every_dispute_of_the_match()
    {
        var sheet = Agreed();
        var person = sheet.Report(_a[1], _b[1], "not that person", End.AddHours(1)).Value;
        var score = sheet.OpenDispute(_b[0], new Score(3, 3), "a draw", End.AddHours(1)).Value;

        sheet.Decide(person, DisputeDecision.NoResult, Guid.NewGuid(), "another man", End.AddHours(2)).Value.ShouldBe([person, score]);

        score.Decision.ShouldBe(DisputeDecision.NoResult);
        (sheet.Result.Status, sheet.Result.Source, sheet.Result.Score).ShouldBe((ResultStatus.Accepted, ResultSource.NoResult, null));
        sheet.CheckReport(_a[0], End.AddHours(3)).ShouldBe(MatchesErrors.DisputeClosed);
        sheet.Pass(ResultDeadline.ResultFinal, End.AddHours(24));
        sheet.IsFinalizedNow.ShouldBeTrue("the penalties wait for late entries");
    }

    [Fact]
    public void Players_should_answer_once_and_only_when_asked()
    {
        var sheet = Agreed();
        var dispute = sheet.Report(_a[1], _b[1], "not that person", End).Value;
        sheet.Answer(dispute, _a[0], DisputeAnswerValue.DontKnow, End).Error.ShouldBe(MatchesErrors.DisputeNotFound, "not asked yet");
        dispute.Ask(End.AddMinutes(1));
        dispute.Ask(End.AddMinutes(2));
        dispute.AskedAt.ShouldBe(End.AddMinutes(1));

        sheet.AskedAbout(dispute).ShouldBe([_a[0], _b[0]], ignoreOrder: true);
        sheet.Answer(dispute, _b[1], DisputeAnswerValue.SamePerson, End).Error.ShouldBe(MatchesErrors.DisputeNotFound, "a party");
        sheet.Answer(dispute, _a[0], DisputeAnswerValue.ScoreA, End).Error.ShouldBe(MatchesErrors.WrongAnswer);
        sheet.Answer(dispute, _a[0], DisputeAnswerValue.OtherPerson, End).IsSuccess.ShouldBeTrue();
        sheet.Answer(dispute, _a[0], DisputeAnswerValue.OtherPerson, End).IsSuccess.ShouldBeTrue();
        sheet.Answer(dispute, _a[0], DisputeAnswerValue.DontKnow, End).Error.ShouldBe(MatchesErrors.AlreadyAnswered);
        sheet.Answers.Count.ShouldBe(1);

        sheet.Decide(dispute, DisputeDecision.Rejected, Guid.NewGuid(), "it was", End.AddHours(1));
        sheet.Answer(dispute, _b[0], DisputeAnswerValue.SamePerson, End.AddHours(1)).Error.ShouldBe(MatchesErrors.DisputeDecided);
    }

    // ---- late leavers ----

    [Fact]
    public void Only_who_left_late_for_good_and_was_not_replaced_should_pay()
    {
        var lobby = LobbyOf(10);
        var players = lobby.Taken.Select(s => s.PlayerId).Skip(1).ToList();
        lobby.Leave(players[0], Start.AddHours(-30));
        lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Start.AddHours(-29));
        for (var i = 1; i <= 3; i++)
        {
            lobby.Leave(players[i], Start.AddHours(-10).AddMinutes(i));
        }

        lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Start.AddHours(-9));   // the place of players[1]
        lobby.Take(players[3], SeatSource.Join, isNew: false, Start.AddHours(-8));   // back, into the place of players[2]
        lobby.LateLeavers.ShouldBeEmpty();

        lobby.Leave(players[3], Start.AddHours(-7));
        lobby.LateLeavers.ShouldBe([players[3]]);
    }

    // ---- helpers ----

    /// <summary>5:3 at the end of the match.</summary>
    private ResultSheet Agreed()
    {
        var sheet = Entered(2);
        sheet.SendScore(_a[0], new Score(5, 3), End);
        sheet.SendScore(_b[0], new Score(5, 3), End);
        return sheet;
    }

    private ResultSheet Entered(int perSide)
    {
        var sheet = SheetOf(perSide);
        _a.Concat(_b).ToList().ForEach(id => Enter(id));
        return sheet;
    }

    private void Enter(Guid playerId, string method = "Qr") =>
        _entries.Add(new MatchEntry(playerId, Start, method, method == "Qr" ? null : "PhoneOff", IsOffline: false, "Vüqar"));

    private ResultSheet SheetOf(int perSide, bool split = true)
    {
        var lobby = LobbyOf(2 * perSide);
        var ids = lobby.Taken.Select(s => s.PlayerId).ToList();
        _a.Clear();
        _b.Clear();
        _a.AddRange(ids.Take(perSide));
        _b.AddRange(ids.Skip(perSide));
        if (split)
        {
            lobby.Split(_a, _b, _b[0], Start.AddHours(-1)).IsSuccess.ShouldBeTrue();
        }

        return new ResultSheet(lobby, MatchResult.Of(lobby.Match), [], [], [], new MatchAttendance(_entries, []), new MatchesOptions());
    }

    private static Lobby LobbyOf(int players)
    {
        var field = new MatchField(
            Guid.NewGuid(), "1", "Arena", "Street", "Yasamal", new Point(49.8, 40.3) { SRID = 4326 }, "5x5", Indoor: true);
        var match = Match.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Start, End, 6000, field,
            new Conditions(MatchAccess.Open, null, null, null), InviteCodes.New(), Platform, Start.AddDays(-3));
        var lobby = new Lobby(match, []);
        lobby.Take(match.CaptainId, SeatSource.Captain, isNew: false, Start.AddDays(-3));
        for (var i = 1; i < players; i++)
        {
            lobby.Take(Guid.NewGuid(), SeatSource.Join, isNew: false, Start.AddDays(-3).AddMinutes(i)).IsSuccess.ShouldBeTrue();
        }

        return lobby;
    }
}
