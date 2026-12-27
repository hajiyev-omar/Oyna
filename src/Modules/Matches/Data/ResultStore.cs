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
            var sheet = await SheetAsync(
                lobby, saved ?? MatchResult.Of(match), db.ScoreReports, db.Disputes, db.DisputeAnswers, cancellationToken);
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
    public async Task<ResultSheet?> ReadAsync(Guid matchId, CancellationToken cancellationToken)
    {
        if (await db.Matches.AsNoTracking().SingleOrDefaultAsync(m => m.Id == matchId, cancellationToken) is not { } match)
        {
            return null;
        }

        var lobby = new Lobby(match, await db.Seats.AsNoTracking().Where(s => s.MatchId == matchId).ToListAsync(cancellationToken));
        var saved = await db.Results.AsNoTracking().SingleOrDefaultAsync(r => r.MatchId == matchId, cancellationToken);
        return await SheetAsync(
            lobby, saved ?? MatchResult.Of(match),
            db.ScoreReports.AsNoTracking(), db.Disputes.AsNoTracking(), db.DisputeAnswers.AsNoTracking(), cancellationToken);
    }

    /// <summary><see cref="ChangeAsync"/> for the match of a dispute.</summary>
    public async Task<Result> ChangeDisputeAsync(
        Guid disputeId, Func<ResultSheet, Dispute, Result> change, CancellationToken cancellationToken) =>
        await MatchOfAsync(disputeId, cancellationToken) is { } matchId
            ? await ChangeAsync(matchId, sheet => change(sheet, sheet.Disputes.Single(d => d.Id == disputeId)), cancellationToken)
            : MatchesErrors.DisputeNotFound;

    /// <summary><see cref="ReadAsync"/> for the match of a dispute. Null when there is no such dispute.</summary>
    public async Task<(ResultSheet Sheet, Dispute Dispute)?> ReadDisputeAsync(Guid disputeId, CancellationToken cancellationToken) =>
        await MatchOfAsync(disputeId, cancellationToken) is { } matchId
        && await ReadAsync(matchId, cancellationToken) is { } sheet
            ? (sheet, sheet.Disputes.Single(d => d.Id == disputeId))
            : null;

    private Task<Guid?> MatchOfAsync(Guid disputeId, CancellationToken cancellationToken) =>
        db.Disputes.Where(d => d.Id == disputeId).Select(d => (Guid?)d.MatchId).SingleOrDefaultAsync(cancellationToken);

    private async Task<ResultSheet> SheetAsync(
        Lobby lobby,
        MatchResult result,
        IQueryable<ScoreReport> reports,
        IQueryable<Dispute> disputes,
        IQueryable<DisputeAnswer> answers,
        CancellationToken cancellationToken)
    {
        var id = lobby.Match.Id;
        return new ResultSheet(
            lobby,
            result,
            await reports.Where(r => r.MatchId == id).ToListAsync(cancellationToken),
            await disputes.Where(d => d.MatchId == id).OrderBy(d => d.Number).ToListAsync(cancellationToken),
            await answers.Where(a => db.Disputes.Any(d => d.Id == a.DisputeId && d.MatchId == id)).ToListAsync(cancellationToken),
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
