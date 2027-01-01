using Bookings.Contracts;
using Fields.Contracts;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Players.Contracts;
using Settings.Contracts;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Position = Matches.Domain.Position;

namespace Matches.Data;

/// <summary>
/// Matches of the seeded players on the bookings of the seed: every state of M-18, M-22, M-23, M-24 and M-26 for the first player.
/// A booking that has its match is left alone.
/// </summary>
internal static class DevelopmentSeed
{
    private enum Outcome
    {
        /// <summary>Nobody was scanned and nobody sent a score.</summary>
        NoResult,

        /// <summary>Everybody was scanned or missed and nobody sent a score. Long over: it changes no rating and sets no timer.</summary>
        OldNoResult,
        Final,
        AwaitingScores,
        OneSubmitted,

        /// <summary>Final when the waiting times of Development are over, a few minutes after the seed.</summary>
        Accepted,
        ScoreDispute,
        PersonDispute,
    }

    /// <param name="Players">Indexes of the seeded players: the captain first, then in the order of joining.</param>
    private sealed record Spec(Conditions Conditions, int[] Players)
    {
        public int? WrittenIn { get; init; }

        public int[] Requests { get; init; } = [];

        public int[] Invitations { get; init; } = [];

        public bool HasSplit { get; init; }

        /// <summary>The captain first. Everybody else is on side A. Without it the sides are suggested.</summary>
        public int[] SideB { get; init; } = [];

        public int? LateLeaver { get; init; }

        public int[] Missed { get; init; } = [];

        /// <summary>For a match that was played.</summary>
        public Outcome? Outcome { get; init; }

        public MatchStatus Status { get; init; } = MatchStatus.Active;
    }

    private static readonly Conditions Open = new(MatchAccess.Open, null, null, null);
    private static readonly Conditions Closed = new(MatchAccess.Closed, null, null, null);

    /// <summary>By the index of the booking.</summary>
    private static readonly Dictionary<int, Spec> Specs = new()
    {
        // Three requests wait for Ömər, one of them from a new player.
        [0] = new(new Conditions(MatchAccess.OpenByRequest, 1200, 1700, Position.Goalkeeper), [0, 6, 8])
        {
            WrittenIn = 6,
            Requests = [7, 9, 19],
        },
        [1] = new(Open, [6, 0, 5, 10, 11, 12, 1, 2, 3, 16]) { HasSplit = true },
        [2] = new(Closed, [5, 13, 14]) { Invitations = [0, 10] },
        [3] = new(Open, [1, 4, 13, 17]),
        // Open for entry now; the player without a photo is in it.
        [50] = new(Open, [0, 1, 5, 6, 7, 9, 10, 11, 12, 18]) { HasSplit = true },
        // Tomorrow for the calendar of the owner, closed for strangers.
        [51] = new(Closed, [24, 25, 26, 27, 28, 29]),
        [52] = new(Closed, [30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43]),
        [60] = Played(Outcome.AwaitingScores, [0, 1, 5, 6, 7], [8, 9, 10, 11, 12]),
        [61] = Played(Outcome.OneSubmitted, [5, 1, 6, 7, 8], [0, 9, 10, 11, 12]),
        [62] = Played(Outcome.ScoreDispute, [0, 1, 5, 6, 7], [8, 9, 10, 11, 12]),
        [63] = Played(Outcome.Accepted, [6, 0, 5, 16, 7], [8, 9, 10, 11, 12]),
        [64] = Played(Outcome.PersonDispute, [1, 0, 5, 6, 7], [9, 8, 10, 11, 12]),
        [100] = new(Open, [0, 5, 6, 7, 8, 9, 10, 11, 12, 15])
        {
            HasSplit = true, Status = MatchStatus.Finished, Outcome = Outcome.NoResult,
        },
        [101] = new(Open, [0, 8, 12, 14, 15, 18]) { Status = MatchStatus.Cancelled },
        // Full, then one left too late and one did not come: four against four.
        [102] = Played(Outcome.Final, [0, 5, 6, 7], [8, 9, 10, 16, 13]) with
        {
            Players = [0, 5, 6, 7, 8, 9, 10, 16, 13, 14], LateLeaver = 14, Missed = [13],
        },
    };

    /// <summary>The first of the old matches, which are for the analytics of the owner.</summary>
    private const int FirstOld = 200;

    /// <summary>Old matches with one player who did not come: three of the last 14, five of the 14 before.</summary>
    private static readonly int[] OldWithNoShow = [1, 6, 11, 15, 17, 20, 22, 25];

    /// <summary>The old ones are all alike: ten of the 64 players of the other teams, in turn.</summary>
    private static Spec SpecOf(int index)
    {
        if (index < FirstOld)
        {
            return Specs[index];
        }

        var number = index - FirstOld;
        int[] players = [.. Enumerable.Range(0, 10).Select(i => 20 + (((number * 10) + i) % 64))];
        return Played(Outcome.OldNoResult, players[..5], players[5..]) with { Missed = OldWithNoShow.Contains(number) ? [players[7]] : [] };
    }

    private static Spec Played(Outcome outcome, int[] sideA, int[] sideB) =>
        new(Open, [.. sideA, .. sideB]) { HasSplit = true, SideB = sideB, Status = MatchStatus.Finished, Outcome = outcome };

    /// <returns>Matches that were scanned, with the players who did not come.</returns>
    public static async Task<IReadOnlyList<(Guid MatchId, IReadOnlyList<Guid> Missed)>> RunAsync(
        MatchesDbContext db,
        IDbContextOutbox<MatchesDbContext> outbox,
        IBookingsQueries bookings,
        IFieldsQueries fields,
        IPlayersQueries players,
        PlatformSettings platform,
        IReadOnlyList<(int Index, Guid BookingId)> seededBookings,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var summaries = await players.GetSummariesAsync(playerIds, cancellationToken);
        foreach (var (index, bookingId) in seededBookings)
        {
            if (await db.Matches.AnyAsync(m => m.BookingId == bookingId, cancellationToken)
                || await bookings.GetHoldAsync(bookingId, cancellationToken) is not { } booking)
            {
                continue;
            }

            var card = (await fields.GetFieldCardAsync(booking.FieldId, cancellationToken))!;
            var match = Add(db, SpecOf(index), booking, card, platform, playerIds, summaries, now);
            await db.SaveChangesAsync(cancellationToken);
            if (match.Status == MatchStatus.Active)
            {
                await outbox.ScheduleAsync(new MatchesModule.GatheringEnded(match.Id), match.GatherDeadline + Match.TimerDelay);
            }
        }

        await transaction.CommitAsync(cancellationToken);

        var scanned = seededBookings.Where(b => SpecOf(b.Index).Outcome is not (null or Outcome.NoResult)).ToList();
        var bookingIds = scanned.Select(b => b.BookingId).ToList();
        var ids = await db.Matches.Where(m => bookingIds.Contains(m.BookingId))
            .ToDictionaryAsync(m => m.BookingId, m => m.Id, cancellationToken);
        return
        [
            .. scanned.Where(b => ids.ContainsKey(b.BookingId))
                .Select(b => (ids[b.BookingId], (IReadOnlyList<Guid>)[.. SpecOf(b.Index).Missed.Select(p => playerIds[p])])),
        ];
    }

    /// <summary>
    /// Scores and disputes, by the same rules as from the app, after Access has written who entered. A match that has a result is
    /// left alone.
    /// </summary>
    public static async Task AddResultAsync(
        MatchesDbContext db,
        ResultStore results,
        (int Index, Guid BookingId) booking,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (SpecOf(booking.Index).Outcome is not { } outcome
            || await db.Matches.AsNoTracking().SingleOrDefaultAsync(m => m.BookingId == booking.BookingId, cancellationToken) is not { } match
            || await db.Results.AnyAsync(r => r.MatchId == match.Id, cancellationToken))
        {
            return;
        }

        if (outcome == Outcome.OldNoResult)
        {
            var result = MatchResult.Of(match);
            result.Accept(ResultSource.NoResult, score: null, disputeUntil: null, ratingAt: result.NoResultAt);
            result.Close(result.NoResultAt);
            db.Results.Add(result);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var saved = await results.ChangeAsync(match.Id, sheet => Play(sheet, outcome, playerIds, now), cancellationToken);
        if (saved.IsFailure)
        {
            throw new InvalidOperationException($"The result of the seeded match {booking.Index}: {saved.Error.Code}.");
        }
    }

    private static Result Play(ResultSheet sheet, Outcome outcome, IReadOnlyList<Guid> playerIds, DateTimeOffset now)
    {
        var after = sheet.Match.EndsAt.AddMinutes(10);
        switch (outcome)
        {
            case Outcome.NoResult:
                sheet.Pass(ResultDeadline.NoResult, sheet.Result.NoResultAt);
                return Result.Success();
            case Outcome.Final:
                var agreed = Send(new Score(5, 3), new Score(5, 3), after);
                sheet.Pass(ResultDeadline.ResultFinal, sheet.Result.RatingAt ?? now);
                return agreed;
            case Outcome.OneSubmitted:
                return sheet.SendScore(sheet.ScorerOf(Side.A)!.Value, new Score(4, 2), now);
            case Outcome.Accepted:
                return Send(new Score(3, 2), new Score(3, 2), now);
            case Outcome.ScoreDispute:
                var different = Send(new Score(5, 3), new Score(4, 4), after);
                if (different.IsSuccess)
                {
                    var score = sheet.Disputes[0];
                    score.Write(score.SecondPlayerId!.Value, "Son dəqiqədə bərabərlik qolunu vurduq, hakim də gördü.");
                    score.Ask(now);
                    sheet.Answer(score, playerIds[5], DisputeAnswerValue.ScoreA, now);
                    sheet.Answer(score, playerIds[9], DisputeAnswerValue.ScoreB, now);
                }

                return different;
            case Outcome.PersonDispute:
                var same = Send(new Score(2, 1), new Score(2, 1), after);
                if (same.IsFailure)
                {
                    return same;
                }

                var report = sheet.Report(playerIds[5], playerIds[10], "Meydançada onun yerinə başqa adam oynayırdı.", after.AddMinutes(1));
                if (report.IsSuccess)
                {
                    report.Value.Ask(now);
                }

                return report;
            default:
                return Result.Success();
        }

        Result Send(Score a, Score b, DateTimeOffset at) =>
            sheet.SendScore(sheet.ScorerOf(Side.A)!.Value, a, at) is { IsFailure: true } refused
                ? refused
                : sheet.SendScore(sheet.ScorerOf(Side.B)!.Value, b, at);
    }

    private static Match Add(
        MatchesDbContext db,
        Spec spec,
        SlotHold booking,
        FieldCard card,
        PlatformSettings platform,
        IReadOnlyList<Guid> playerIds,
        IReadOnlyDictionary<Guid, PlayerSummary> summaries,
        DateTimeOffset now)
    {
        var isLater = booking.StartsAt > now.AddDays(1);
        var createdAt = isLater ? now.AddHours(-1) : booking.StartsAt.AddDays(spec.Status == MatchStatus.Active ? -2 : -5);
        var match = Match.Create(
            Guid.NewGuid(), booking.BookingId, playerIds[spec.Players[0]], booking.StartsAt, booking.EndsAt, booking.PriceMinor,
            new MatchField(
                booking.FieldId, card.Name, card.ComplexName, card.Address, card.District,
                new Point(card.Longitude, card.Latitude) { SRID = 4326 }, card.Format, card.Indoor),
            spec.Conditions, InviteCodes.New(), platform, createdAt);
        db.Matches.Add(match);

        var lobby = new Lobby(match, []);
        foreach (var (player, minute) in spec.Players.Select((p, i) => (p, i)))
        {
            var source = minute == 0 ? SeatSource.Captain : player == spec.WrittenIn ? SeatSource.WrittenIn : SeatSource.Join;
            var id = playerIds[player];
            db.Seats.Add(lobby.Take(id, source, summaries[id].IsNew, createdAt.AddMinutes(minute)).Value);
        }

        if (spec.LateLeaver is { } leaver)
        {
            lobby.Leave(playerIds[leaver], booking.StartsAt.AddHours(-6));
        }

        db.OpenJoins.AddRange(spec.Requests.Select((p, i) => new OpenJoin
        {
            MatchId = match.Id, PlayerId = playerIds[p], Kind = JoinKind.Request, CreatedBy = playerIds[p], CreatedAt = createdAt.AddMinutes(30 + i),
        }));
        db.OpenJoins.AddRange(spec.Invitations.Select(p => new OpenJoin
        {
            MatchId = match.Id, PlayerId = playerIds[p], Kind = JoinKind.Invitation, CreatedBy = match.CaptainId, CreatedAt = createdAt.AddMinutes(30),
        }));

        if (spec.HasSplit)
        {
            var splitAt = spec.Status == MatchStatus.Finished ? booking.StartsAt.AddMinutes(-30) : createdAt.AddMinutes(30);
            var everybody = lobby.Taken.Select(s => new SplitPlayer(s.PlayerId, summaries[s.PlayerId].Rating)).ToList();
            if (spec.SideB is [])
            {
                var sides = SplitPlanner.Suggest(everybody, match.CaptainId, Random.Shared);
                lobby.Split(sides.A, sides.B, sides.B[0], splitAt);
            }
            else
            {
                List<Guid> sideB = [.. spec.SideB.Select(p => playerIds[p])];
                lobby.Split([.. everybody.Select(p => p.Id).Except(sideB)], sideB, sideB[0], splitAt);
            }
        }

        if (spec.Status == MatchStatus.Finished)
        {
            match.Finish();
        }
        else if (spec.Status == MatchStatus.Cancelled)
        {
            lobby.Cancel(CancelReason.NotGathered, match.GatherDeadline + Match.TimerDelay);
        }

        return match;
    }
}
