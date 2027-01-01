namespace Championships.Domain;

/// <summary>In the order they are played.</summary>
internal enum Stage
{
    /// <summary>Also every game of a league.</summary>
    Group,
    RoundOf32,
    RoundOf16,
    QuarterFinal,
    SemiFinal,
    ThirdPlace,
    Final,
}

internal enum Side
{
    A,
    B,
}

internal enum ResultKind
{
    Played,

    /// <summary>One team did not come or was excluded: 3:0 without scorers.</summary>
    Technical,
}

/// <summary>Why the last change of the time did not happen. The first four come from Bookings by name.</summary>
internal enum SlotProblem
{
    SlotTaken,
    FieldNotSuitable,
    OutsideOpeningHours,
    TooFarAhead,
    TeamBusy,
}

/// <summary>A field and an hour. The names are copied, as a match does: the complex can be hidden later.</summary>
internal sealed record GameSlot(Guid FieldId, string FieldName, string ComplexName, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    public const int Minutes = 60;

    /// <summary>The names can have changed since.</summary>
    public bool IsSameAs(GameSlot? other) =>
        other is not null && (FieldId, StartsAt, EndsAt) == (other.FieldId, other.StartsAt, other.EndsAt);

    public bool Overlaps(GameSlot other) => StartsAt < other.EndsAt && other.StartsAt < EndsAt;
}

internal sealed record GameResult(ResultKind Kind, int ScoreA, int ScoreB, int? PenaltiesA, int? PenaltiesB)
{
    public const int TechnicalScore = 3;

    /// <summary>Null for a draw without penalties.</summary>
    public Side? Winner => Math.Sign(ScoreA != ScoreB ? ScoreA - ScoreB : (PenaltiesA - PenaltiesB) ?? 0) switch
    {
        > 0 => Side.A,
        < 0 => Side.B,
        _ => null,
    };

    public static GameResult TechnicalDefeat(Side loser) => new(
        ResultKind.Technical, loser == Side.A ? 0 : TechnicalScore, loser == Side.B ? 0 : TechnicalScore, null, null);

    /// <summary>For the log.</summary>
    public override string ToString() =>
        $"{ScoreA}:{ScoreB}{(PenaltiesA is null ? string.Empty : $" (pen. {PenaltiesA}:{PenaltiesB})")}"
        + (Kind == ResultKind.Technical ? " technical" : string.Empty);
}

/// <summary>Goals of one player in one game.</summary>
internal sealed class Goal
{
    public Guid GameId { get; init; }

    /// <summary>With <see cref="PlayerId"/> a foreign key to the squad: nobody else can score.</summary>
    public Guid ApplicationId { get; init; }

    public Guid PlayerId { get; init; }

    public int Count { get; init; }
}

/// <summary>
/// A game of a championship. The teams are approved applications, null while they are not known. Changed only by
/// <see cref="Tournament"/>.
/// </summary>
internal sealed class Game
{
    private Game()
    {
    }

    public Guid Id { get; private set; }

    public Guid ChampionshipId { get; private set; }

    /// <summary>From 1 in the order of the rounds.</summary>
    public int Number { get; private set; }

    public Stage Stage { get; private set; }

    /// <summary>1 is A. Only in a group.</summary>
    public int? GroupNo { get; private set; }

    /// <summary>Only in a group.</summary>
    public int? Round { get; private set; }

    public Guid? ApplicationA { get; private set; }

    public Guid? ApplicationB { get; private set; }

    /// <summary>A1: the first of group A. W13: the winner of game 13, L13: its loser. Null when the team is here from the start.</summary>
    public string? FromA { get; private set; }

    public string? FromB { get; private set; }

    public GameSlot? Slot { get; private set; }

    /// <summary>Asked from Bookings and not answered yet. <see cref="Slot"/> is valid until then.</summary>
    public GameSlot? Pending { get; private set; }

    public Guid? PendingBy { get; private set; }

    /// <summary>Of the last request to Bookings: an answer to an earlier one does nothing.</summary>
    public long RequestNo { get; private set; }

    public SlotProblem? SlotProblem { get; private set; }

    // Columns of their own instead of a complex type as the slot: EF does not see that a score of 0 has become null.
    public ResultKind? ResultKind { get; private set; }

    public int? ResultScoreA { get; private set; }

    public int? ResultScoreB { get; private set; }

    public int? ResultPenaltiesA { get; private set; }

    public int? ResultPenaltiesB { get; private set; }

    public GameResult? Result => ResultKind is { } kind
        ? new GameResult(kind, ResultScoreA!.Value, ResultScoreB!.Value, ResultPenaltiesA, ResultPenaltiesB)
        : null;

    /// <summary>Grows with every result, correction and removal.</summary>
    public int ResultNo { get; private set; }

    public List<Goal> Goals { get; private set; } = [];

    /// <summary>The current time and the one that is asked for: both are kept free for the teams.</summary>
    public IEnumerable<GameSlot> Times => new[] { Slot, Pending }.OfType<GameSlot>();

    public static Game Create(Guid id, Guid championshipId, PlannedGame plan) => new()
    {
        Id = id,
        ChampionshipId = championshipId,
        Number = plan.Number,
        Stage = plan.Stage,
        GroupNo = plan.GroupNo,
        Round = plan.Round,
        ApplicationA = plan.A.TeamId,
        ApplicationB = plan.B.TeamId,
        FromA = plan.A.From,
        FromB = plan.B.From,
    };

    public Guid? TeamOf(Side side) => side == Side.A ? ApplicationA : ApplicationB;

    public bool Has(Guid applicationId) => ApplicationA == applicationId || ApplicationB == applicationId;

    public bool HasStarted(DateTimeOffset now) => Slot?.StartsAt <= now;

    public bool IsLive(DateTimeOffset now) => HasStarted(now) && now < Slot!.EndsAt && Result is null;

    public void SetTeams(Guid? a, Guid? b) => (ApplicationA, ApplicationB) = (a, b);

    public void Ask(GameSlot slot, Guid adminId) => (Pending, PendingBy, RequestNo, SlotProblem) = (slot, adminId, RequestNo + 1, null);

    /// <summary>A game that is over keeps the name it was played under.</summary>
    public void RenameField(Guid fieldId, string fieldName, string complexName, DateTimeOffset now)
    {
        Slot = Renamed(Slot);
        Pending = Renamed(Pending);

        GameSlot? Renamed(GameSlot? slot) => slot?.FieldId == fieldId && slot.EndsAt > now
            ? slot with { FieldName = fieldName, ComplexName = complexName }
            : slot;
    }

    public void Take() => (Slot, Pending, PendingBy) = (Pending, null, null);

    public void Refuse(SlotProblem problem) => (Pending, PendingBy, SlotProblem) = (null, null, problem);

    public void Clear(SlotProblem? problem) =>
        (Slot, Pending, PendingBy, RequestNo, SlotProblem) = (null, null, null, RequestNo + 1, problem);

    public void SetResult(GameResult? result, IEnumerable<Goal> goals)
    {
        (ResultKind, ResultScoreA, ResultScoreB) = (result?.Kind, result?.ScoreA, result?.ScoreB);
        (ResultPenaltiesA, ResultPenaltiesB) = (result?.PenaltiesA, result?.PenaltiesB);
        (ResultNo, SlotProblem) = (ResultNo + 1, null);
        Goals.Clear();
        Goals.AddRange(goals);
    }
}
