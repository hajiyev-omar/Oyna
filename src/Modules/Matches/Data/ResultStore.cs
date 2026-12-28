using Access.Contracts;
using Matches.Contracts;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Matches.Data;

/// <summary>Reads and changes the result of a match. Changes run in <see cref="MatchStore"/>, under the lock of the match row.</summary>
internal sealed class ResultStore(
    MatchesDbContext db,
    MatchStore store,
    IDbContextOutbox<MatchesDbContext> outbox,
    IAccessQueries access,
    IOptions<MatchesOptions> options,
    TimeProvider clock)
{
    /// <summary>
    /// Saves what <paramref name="change"/> did, unless it returned an error, with the timers it needs and, when the result is
    /// final now, the event for the rating. The first change after the end of the match creates the result.
    /// </summary>
    public Task<Result> ChangeAsync(Guid matchId, Func<ResultSheet, Result> change, CancellationToken cancellationToken) =>
        store.ChangeAsync(matchId, playerId: null, async lobby =>
        {
            var match = lobby.Match;
            var saved = await db.Results.SingleOrDefaultAsync(r => r.MatchId == match.Id, cancellationToken);
            var sheet = await LoadAsync(lobby, saved ?? MatchResult.Of(match), cancellationToken);
            if (saved is null && match.StatusAt(clock.GetUtcNow()) == MatchStatus.Finished)
            {
                db.Results.Add(sheet.Result);
                sheet.Wait(ResultDeadline.NoResult, sheet.Result.NoResultAt);
            }

            var result = change(sheet);
            if (result.IsFailure)
            {
                return result;
            }

            db.ScoreReports.AddRange(sheet.Reports.Where(r => db.Entry(r).State == EntityState.Detached));
            db.Disputes.AddRange(sheet.Disputes.Where(d => db.Entry(d).State == EntityState.Detached));
            db.DisputeAnswers.AddRange(sheet.Answers.Where(a => db.Entry(a).State == EntityState.Detached));
            foreach (var (deadline, at) in sheet.Deadlines)
            {
                await outbox.ScheduleAsync(MessageFor(deadline, match.Id), at + Match.TimerDelay);
            }

            if (sheet.IsFinalizedNow)
            {
                await outbox.PublishAsync(FinalizedEvent(sheet));
            }

            return result;
        }, cancellationToken);

    /// <summary>Without a lock, to look at. Null when there is no such match.</summary>
    public async Task<ResultSheet?> ReadAsync(Guid matchId, CancellationToken cancellationToken) =>
        (await ReadAsync([matchId], cancellationToken)).GetValueOrDefault(matchId);

    /// <summary>For a page of matches with a fixed number of queries. Unknown matches are absent.</summary>
    public async Task<IReadOnlyDictionary<Guid, ResultSheet>> ReadAsync(
        IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        var matches = await db.Matches.AsNoTracking().Where(m => matchIds.Contains(m.Id)).ToListAsync(cancellationToken);
        var seats = await db.Seats.AsNoTracking().Where(s => matchIds.Contains(s.MatchId)).ToListAsync(cancellationToken);
        var results = await db.Results.AsNoTracking()
            .Where(r => matchIds.Contains(r.MatchId))
            .ToDictionaryAsync(r => r.MatchId, cancellationToken);
        var reports = await db.ScoreReports.AsNoTracking().Where(r => matchIds.Contains(r.MatchId)).ToListAsync(cancellationToken);
        var disputes = await db.Disputes.AsNoTracking()
            .Where(d => matchIds.Contains(d.MatchId))
            .OrderBy(d => d.Number)
            .ToListAsync(cancellationToken);
        var answers = await db.DisputeAnswers.AsNoTracking()
            .Where(a => db.Disputes.Any(d => d.Id == a.DisputeId && matchIds.Contains(d.MatchId)))
            .ToListAsync(cancellationToken);
        var attendance = await access.GetAttendanceAsync(matchIds, cancellationToken);
        return matches.ToDictionary(m => m.Id, m =>
        {
            List<Dispute> own = disputes.FindAll(d => d.MatchId == m.Id);
            return new ResultSheet(
                new Lobby(m, seats.FindAll(s => s.MatchId == m.Id)),
                results.GetValueOrDefault(m.Id) ?? MatchResult.Of(m),
                reports.FindAll(r => r.MatchId == m.Id),
                own,
                answers.FindAll(a => own.Exists(d => d.Id == a.DisputeId)),
                attendance[m.Id],
                options.Value);
        });
    }

    /// <summary><see cref="ChangeAsync"/> for the match of a dispute.</summary>
    public async Task<Result> ChangeDisputeAsync(
        Guid disputeId, Func<ResultSheet, Dispute, Result> change, CancellationToken cancellationToken) =>
        await MatchOfAsync(disputeId, cancellationToken) is { } matchId
            ? await ChangeAsync(matchId, sheet => change(sheet, sheet.Disputes.Single(d => d.Id == disputeId)), cancellationToken)
            : MatchesErrors.DisputeNotFound;

    /// <summary><see cref="ReadAsync(Guid, CancellationToken)"/> for the match of a dispute. Null when there is no such dispute.</summary>
    public async Task<(ResultSheet Sheet, Dispute Dispute)?> ReadDisputeAsync(Guid disputeId, CancellationToken cancellationToken) =>
        await MatchOfAsync(disputeId, cancellationToken) is { } matchId
        && await ReadAsync(matchId, cancellationToken) is { } sheet
            ? (sheet, sheet.Disputes.Single(d => d.Id == disputeId))
            : null;

    private Task<Guid?> MatchOfAsync(Guid disputeId, CancellationToken cancellationToken) =>
        db.Disputes.Where(d => d.Id == disputeId).Select(d => (Guid?)d.MatchId).SingleOrDefaultAsync(cancellationToken);

    private async Task<ResultSheet> LoadAsync(Lobby lobby, MatchResult result, CancellationToken cancellationToken)
    {
        var id = lobby.Match.Id;
        return new ResultSheet(
            lobby,
            result,
            await db.ScoreReports.Where(r => r.MatchId == id).ToListAsync(cancellationToken),
            await db.Disputes.Where(d => d.MatchId == id).OrderBy(d => d.Number).ToListAsync(cancellationToken),
            await db.DisputeAnswers.Where(a => db.Disputes.Any(d => d.Id == a.DisputeId && d.MatchId == id)).ToListAsync(cancellationToken),
            (await access.GetAttendanceAsync([id], cancellationToken))[id],
            options.Value);
    }

    private static object MessageFor(ResultDeadline deadline, Guid matchId) => deadline switch
    {
        ResultDeadline.NoResult => new MatchesModule.NoResult(matchId),
        ResultDeadline.ScoreTimeout => new MatchesModule.ScoreTimeout(matchId),
        ResultDeadline.ResultFinal => new MatchesModule.ResultFinal(matchId),
        _ => throw new ArgumentOutOfRangeException(nameof(deadline)),
    };

    private static MatchResultFinalizedV1 FinalizedEvent(ResultSheet sheet)
    {
        var (match, result) = (sheet.Match, sheet.Result);
        var enteredBy = sheet.Attendance.Entries.ToDictionary(e => e.PlayerId, e => e.Method);
        return new MatchResultFinalizedV1(
            Guid.NewGuid(), result.FinalizedAt!.Value, match.Version + 1, match.Id, match.BookingId, result.Source.ToString()!,
            result.ScoreA, result.ScoreB, PlayersOf(Side.A), PlayersOf(Side.B), sheet.Lobby.LateLeavers, sheet.Attendance.NoShows);

        List<ResultPlayer> PlayersOf(Side side) =>
            [.. sheet.Lobby.Taken.Where(s => s.Side == side).Select(s => new ResultPlayer(s.PlayerId, enteredBy.GetValueOrDefault(s.PlayerId)))];
    }
}
