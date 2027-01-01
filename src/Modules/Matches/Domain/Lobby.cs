using SharedKernel;

namespace Matches.Domain;

/// <summary>
/// A match and all its seats, read under the lock of the match row. Every rule about places is here; the unique indexes
/// stay as the guarantee.
/// </summary>
internal sealed class Lobby(Match match, IReadOnlyCollection<Seat> seats)
{
    /// <summary>"Yeni" players who came through the open list: their level is a guess for everyone.</summary>
    public const int MaxNewFromList = 2;

    private readonly List<Seat> _seats = [.. seats];

    public Match Match { get; } = match;

    public IEnumerable<Seat> Taken => _seats.Where(s => s.IsTaken).OrderBy(s => s.SeatNo);

    public int Empty => Match.Capacity - _seats.Count(s => s.IsTaken);

    public bool IsFull => Empty == 0;

    public Seat? Find(Guid playerId) => _seats.SingleOrDefault(s => s.IsTaken && s.PlayerId == playerId);

    /// <summary>Null while the match waits for its start: until then the captain and the players can change it.</summary>
    public Error? CheckOpen(DateTimeOffset now) =>
        Match.StatusAt(now) != MatchStatus.Active ? MatchesErrors.NotActive
        : now >= Match.StartsAt ? MatchesErrors.Started
        : null;

    public Error? CheckCaptain(Guid userId, DateTimeOffset now) =>
        Match.CaptainId == userId ? CheckOpen(now) : MatchesErrors.NotAllowed;

    /// <summary>What the open list asks of a player. A personal invitation skips all of it.</summary>
    public Error? CheckOpenList(Guid playerId, int? visibleRating, bool isNew) =>
        Match.Access == MatchAccess.Closed || NeedsInvitation(playerId) ? MatchesErrors.InvitationNeeded
        : !Match.Conditions.FitsRating(visibleRating) ? MatchesErrors.RatingOutOfRange
        : isNew && !HasPlaceForNew ? MatchesErrors.TooManyNewPlayers
        : null;

    public bool HasPlaceForNew =>
        _seats.Count(s => s.IsTaken && s.WasNew && s.Source is SeatSource.Join or SeatSource.Request) < MaxNewFromList;

    public bool WasEverIn(Guid playerId) => _seats.Any(s => s.PlayerId == playerId);

    /// <summary>The captain removed the player, or wrote them in and they left: the link and the list do not bring them back.</summary>
    public bool NeedsInvitation(Guid playerId) =>
        _seats.Where(s => s.PlayerId == playerId && !s.IsTaken).MaxBy(s => s.EndedAt) is { } last
        && (last.Status == SeatStatus.Removed || last.Source == SeatSource.WrittenIn);

    /// <summary>The captain writes in only friends who have not been in this match yet.</summary>
    public bool WasIn(Guid playerId) => _seats.Any(s => s.PlayerId == playerId && !s.IsTaken);

    /// <summary>S1. A free place that somebody left too late goes first, so the leaver counts as replaced.</summary>
    public Result<Seat> Take(Guid playerId, SeatSource source, bool isNew, DateTimeOffset now)
    {
        if (IsFull)
        {
            return MatchesErrors.MatchFull;
        }

        var busy = _seats.Where(s => s.IsTaken).Select(s => s.SeatNo).ToHashSet();
        var left = _seats.Where(s => s.IsLate && s.ReplacedBySeatId is null && !busy.Contains(s.SeatNo))
            .MinBy(s => s.EndedAt);
        var seatNo = left?.SeatNo ?? Enumerable.Range(1, Match.Capacity).First(no => !busy.Contains(no));

        var seat = new Seat(Match, seatNo, playerId, source, isNew, now);
        if (Match.SplitAt is not null)
        {
            // The sides are confirmed already: the smaller one gets the player.
            seat.Side = Taken.Count(s => s.Side == Side.B) < Taken.Count(s => s.Side == Side.A) ? Side.B : Side.A;
            if (seat.Side == Side.B)
            {
                Match.SideBCaptainId ??= playerId;
            }
        }

        _seats.Add(seat);
        if (left is not null)
        {
            left.ReplacedBySeatId = seat.Id;
        }

        NoteFull(now);
        return seat;
    }

    /// <summary>S2. Late when the free time is over, but never for a friend who was written in without being asked.</summary>
    public Result<bool> Leave(Guid playerId, DateTimeOffset now)
    {
        if (Find(playerId) is not { } seat)
        {
            // Out already: a repeat hears the same as the first time.
            return _seats.Where(s => s.PlayerId == playerId).MaxBy(s => s.EndedAt) is { IsLate: true };
        }

        if (CheckOpen(now) is { } notOpen)
        {
            return notOpen;
        }

        if (playerId == Match.CaptainId)
        {
            return MatchesErrors.CaptainCannotLeave;
        }

        var isLate = now >= Match.FreeLeaveUntil && seat.Source != SeatSource.WrittenIn;
        GiveUp(seat, SeatStatus.Left, now, isLate);
        return isLate;
    }

    /// <summary>S3, by the captain. Never late for the player.</summary>
    public Result Remove(Guid playerId, DateTimeOffset now)
    {
        if (playerId == Match.CaptainId)
        {
            return MatchesErrors.IsCaptain;
        }

        if (Find(playerId) is { } seat)
        {
            GiveUp(seat, SeatStatus.Removed, now);
        }

        return Result.Success();
    }

    /// <summary>
    /// S5. The match of a blocked captain goes to the player who joined first; false when nobody is left to take it, and the
    /// match has to be cancelled.
    /// </summary>
    public bool Block(Guid playerId, DateTimeOffset now)
    {
        if (Find(playerId) is not { } seat)
        {
            return true;
        }

        if (playerId == Match.CaptainId)
        {
            if (Taken.Where(s => s.PlayerId != playerId).MinBy(s => s.CreatedAt) is not { } first)
            {
                return false;
            }

            HandOver(first.PlayerId);
        }

        GiveUp(seat, SeatStatus.Blocked, now);
        return true;
    }

    /// <summary>The captain of the match is always on side A, so a captain from side B takes the split away.</summary>
    public Result HandOver(Guid playerId)
    {
        if (Find(playerId) is not { } seat)
        {
            return MatchesErrors.PlayerNotInMatch;
        }

        Match.CaptainId = playerId;
        if (seat.Side == Side.B)
        {
            (Match.SplitAt, Match.SideBCaptainId) = (null, null);
            _seats.ForEach(s => s.Side = null);
        }

        return Result.Success();
    }

    /// <summary>
    /// Sides make sense when nobody is waited for any more. Confirmed sides stay from the start on; sides that were forgotten can
    /// be confirmed until the end, because a match without them gets no score.
    /// </summary>
    public Error? CheckSplit(Guid userId, DateTimeOffset now) =>
        Match.CaptainId != userId ? MatchesErrors.NotAllowed
        : Match.StatusAt(now) != MatchStatus.Active ? MatchesErrors.NotActive
        : now >= Match.StartsAt && Match.SplitAt is not null ? MatchesErrors.Started
        : IsFull || now >= Match.GatherDeadline ? null
        : MatchesErrors.NotGathered;

    public Result Split(IReadOnlyCollection<Guid> sideA, IReadOnlyCollection<Guid> sideB, Guid captainB, DateTimeOffset now)
    {
        var everybody = Taken.Select(s => s.PlayerId).ToHashSet();
        if (sideA.Count + sideB.Count != everybody.Count
            || !everybody.SetEquals(sideA.Concat(sideB))
            || Math.Abs(sideA.Count - sideB.Count) > 1
            || !sideA.Contains(Match.CaptainId)
            || !sideB.Contains(captainB))
        {
            return MatchesErrors.InvalidSplit;
        }

        foreach (var seat in Taken)
        {
            seat.Side = sideA.Contains(seat.PlayerId) ? Side.A : Side.B;
        }

        (Match.SplitAt, Match.SideBCaptainId) = (now, captainB);
        return Result.Success();
    }

    /// <summary>
    /// The gathering deadline (A3). An early, repeated or late run changes nothing: the state decides, not the message.
    /// </summary>
    public bool MissedGathering(DateTimeOffset now) =>
        CheckOpen(now) is null
        && now >= Match.GatherDeadline
        && !IsFull
        && !(Match.WasFullLate && EmptyWithoutRemoved <= Match.MaxEmptyAfterFull);

    /// <summary>
    /// A match that was full late cannot be cancelled by its captain, and removing players must not be a way around it. Every
    /// place had a player then, so its last one tells who freed it.
    /// </summary>
    private int EmptyWithoutRemoved =>
        _seats.GroupBy(s => s.SeatNo).Count(place =>
            !place.Any(s => s.IsTaken) && place.MaxBy(s => s.EndedAt)!.Status != SeatStatus.Removed);

    /// <summary>
    /// Players who pay for leaving late: nobody took the place and they did not come back.
    /// </summary>
    public IReadOnlyList<Guid> LateLeavers =>
    [
        .. _seats.Where(s => s.IsLate && s.ReplacedBySeatId is null).Select(s => s.PlayerId).Distinct()
            .Where(id => !_seats.Exists(s => s.PlayerId == id && s.Status is (SeatStatus.Taken or SeatStatus.Released))),
    ];

    /// <summary>S4 for everyone who is in the match.</summary>
    /// <param name="note">Only from the owner of the field or an admin, like <paramref name="closingReason"/>.</param>
    public void Cancel(CancelReason reason, DateTimeOffset now, string? note = null, string? closingReason = null)
    {
        Match.Cancel(reason, note, closingReason);
        foreach (var seat in _seats.Where(s => s.IsTaken))
        {
            seat.End(SeatStatus.Released, now);
        }
    }

    /// <summary>Too late for a match that is full, or was full after the free time: only handing over is left (M-28d).</summary>
    public bool CanBeCancelled(DateTimeOffset now) =>
        CheckOpen(now) is null && !(now >= Match.FreeLeaveUntil && (IsFull || Match.WasFullLate));

    private void GiveUp(Seat seat, SeatStatus status, DateTimeOffset now, bool isLate = false)
    {
        NoteFull(now);
        seat.End(status, now, isLate);
        if (Match.SideBCaptainId == seat.PlayerId)
        {
            Match.SideBCaptainId = Taken.FirstOrDefault(s => s.Side == Side.B)?.PlayerId;
        }
    }

    /// <summary>Called when a place is taken and before one is given up: those are the ends of every full time.</summary>
    private void NoteFull(DateTimeOffset now) => Match.WasFullLate |= IsFull && now >= Match.FreeLeaveUntil;
}
