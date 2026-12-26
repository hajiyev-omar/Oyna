using Bookings.Contracts;
using Fields.Contracts;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Players.Contracts;
using Settings.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Position = Matches.Domain.Position;

namespace Matches.Data;

/// <summary>
/// Matches of the seeded players on the bookings of the seed: every state of M-18, M-22, M-23 and M-24 for the first player.
/// A booking that has its match is left alone.
/// </summary>
internal static class DevelopmentSeed
{
    /// <param name="Players">Indexes of the seeded players: the captain first, then in the order of joining.</param>
    private sealed record Spec(Conditions Conditions, int[] Players)
    {
        public int? WrittenIn { get; init; }

        public int[] Requests { get; init; } = [];

        public int[] Invitations { get; init; } = [];

        public bool HasSplit { get; init; }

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
        [100] = new(Open, [0, 5, 6, 7, 8, 9, 10, 11, 12, 15]) { HasSplit = true, Status = MatchStatus.Finished },
        [101] = new(Open, [0, 8, 12, 14, 15, 18]) { Status = MatchStatus.Cancelled },
    };

    public static async Task RunAsync(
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
            var match = Add(db, Specs[index], booking, card, platform, playerIds, summaries, now);
            await db.SaveChangesAsync(cancellationToken);
            if (match.Status == MatchStatus.Active)
            {
                await outbox.ScheduleAsync(new MatchesModule.GatheringEnded(match.Id), match.GatherDeadline + Match.TimerDelay);
            }
        }

        await transaction.CommitAsync(cancellationToken);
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
            var everybody = lobby.Taken.Select(s => new SplitPlayer(s.PlayerId, summaries[s.PlayerId].Rating)).ToList();
            var sides = SplitPlanner.Suggest(everybody, match.CaptainId, Random.Shared);
            lobby.Split(sides.A, sides.B, sides.B[0], createdAt.AddMinutes(30));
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
