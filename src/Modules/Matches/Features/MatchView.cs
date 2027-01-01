using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;

namespace Matches.Features;

/// <summary>What the caller is to a match.</summary>
internal enum Membership
{
    None,
    RequestSent,
    RequestClosed,
    Invited,
    Member,
}

internal sealed record MatchPlayer(
    Guid Id, string Name, string Position, int? Rating, bool IsNew, int SeatNo, bool IsCaptain, bool IsWrittenIn);

internal sealed record Gathering(DateTimeOffset Deadline, bool IsOver);

internal sealed record SideView(Guid? CaptainId, IReadOnlyList<Guid> PlayerIds, int? AverageRating);

internal sealed record SplitView(SideView SideA, SideView SideB, int? Difference)
{
    /// <summary>The averages are of the visible ratings only: an average with a hidden one would tell it.</summary>
    public static SplitView Of(
        Sides sides, Guid captainA, Guid? captainB, IReadOnlyDictionary<Guid, PlayerSummary> players)
    {
        var (a, b) = (AverageOf(sides.A), AverageOf(sides.B));
        return new SplitView(
            new SideView(captainA, sides.A, a), new SideView(captainB, sides.B, b), a is null || b is null ? null : Math.Abs(a.Value - b.Value));

        int? AverageOf(IReadOnlyList<Guid> side) =>
            side.Average(id => players[id].Rating) is { } average ? (int)Math.Round(average) : null;
    }
}

internal sealed record MyPart(
    string Membership, bool IsCaptain, int? RequestCount, bool CanCancel, bool RatingFits, bool PositionFits);

/// <summary>The page of a match (M-18, M-18d, M-18e, M-21), also the answer of the changes of the match itself.</summary>
internal sealed record MatchView(
    Guid Id,
    string Status,
    string? CancelReason,
    string? CancelNote,
    string? ClosingReason,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    FieldView Field,
    int Capacity,
    int TakenSeats,
    long PriceMinor,
    string Access,
    int? RatingMin,
    int? RatingMax,
    string? NeededPosition,
    Gathering Gathering,
    DateTimeOffset FreeLeaveUntil,
    DateTimeOffset EntryOpensAt,
    IReadOnlyList<MatchPlayer> Players,
    SplitView? Split,
    MyPart Me,
    DateTimeOffset ServerTime)
{
    /// <summary>Null when there is no such match, or it is closed and the caller has nothing to do with it.</summary>
    public static async Task<MatchView?> LoadAsync(
        MatchesDbContext db, IPlayersQueries players, Guid matchId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var match = await db.Matches.AsNoTracking().SingleOrDefaultAsync(m => m.Id == matchId, cancellationToken);
        if (match is null)
        {
            return null;
        }

        var seats = await db.Seats.AsNoTracking().Where(s => s.MatchId == matchId).ToListAsync(cancellationToken);
        var open = await db.OpenJoins.AsNoTracking()
            .SingleOrDefaultAsync(j => j.MatchId == matchId && j.PlayerId == userId, cancellationToken);
        if (match.Access == MatchAccess.Closed && open is null && seats.All(s => s.PlayerId != userId))
        {
            return null;
        }

        // For a cancelled match the players at the moment of cancelling.
        var shown = match.Status == MatchStatus.Cancelled ? SeatStatus.Released : SeatStatus.Taken;
        var present = seats.Where(s => s.Status == shown).OrderBy(s => s.SeatNo).ToList();
        var summaries = await players.GetSummariesAsync([.. present.Select(s => s.PlayerId), userId], cancellationToken);

        var isMember = present.Any(s => s.PlayerId == userId);
        var isCaptain = isMember && match.CaptainId == userId;
        var requests = isCaptain
            ? await db.OpenJoins.CountAsync(
                j => j.MatchId == matchId && j.Kind == JoinKind.Request && !j.IsClosed, cancellationToken)
            : (int?)null;
        var caller = summaries.GetValueOrDefault(userId);

        return new MatchView(
            match.Id,
            match.StatusAt(now).ToString(),
            match.CancelReason?.ToString(),
            match.CancelNote,
            match.ClosingReason,
            match.StartsAt,
            match.EndsAt,
            FieldView.Of(match),
            match.Capacity,
            present.Count,
            match.PriceMinor,
            match.Access.ToString(),
            match.RatingMin,
            match.RatingMax,
            match.NeededPosition?.ToString(),
            new Gathering(match.GatherDeadline, now >= match.GatherDeadline),
            match.FreeLeaveUntil,
            match.EntryOpensAt,
            [
                .. present.Select(s =>
                {
                    var player = summaries[s.PlayerId];   // a seat needs a profile, and profiles are never deleted
                    return new MatchPlayer(
                        s.PlayerId, player.Name, player.Position, player.Rating, player.IsNew,
                        s.SeatNo, s.PlayerId == match.CaptainId, s.Source == SeatSource.WrittenIn);
                }),
            ],
            isMember && match.SplitAt is not null
                ? SplitView.Of(new Sides(SideOf(Side.A), SideOf(Side.B)), match.CaptainId, match.SideBCaptainId, summaries)
                : null,
            new MyPart(
                MembershipOf(isMember, open).ToString(),
                isCaptain,
                requests,
                CanCancel: isCaptain && new Lobby(match, seats).CanBeCancelled(now),
                match.Conditions.FitsRating(caller?.Rating),
                match.NeededPosition is null || caller is null || caller.Position == match.NeededPosition.ToString()),
            now);

        List<Guid> SideOf(Side side) => [.. present.Where(s => s.Side == side).Select(s => s.PlayerId)];
    }

    private static Membership MembershipOf(bool isMember, OpenJoin? open) =>
        isMember ? Features.Membership.Member : open switch
        {
            { Kind: JoinKind.Invitation } => Features.Membership.Invited,
            { IsClosed: true } => Features.Membership.RequestClosed,
            { Kind: JoinKind.Request } => Features.Membership.RequestSent,
            _ => Features.Membership.None,
        };
}
