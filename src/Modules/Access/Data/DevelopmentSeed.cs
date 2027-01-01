using Access.Consumers;
using Access.Domain;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Access.Data;

/// <summary>
/// Staff of the seeded complexes, tickets for all their matches that are not over (also for those made before tickets existed),
/// a few entries in a match that is open for entry now, and all entries of those that were played.
/// </summary>
internal static class DevelopmentSeed
{
    private const string ScannerPhone = "+994500000400";
    private const string ManagerPhone = "+994500000401";

    /// <summary>Who is in already. The first player, the captain, still has to be scanned.</summary>
    private const int Entered = 3;

    public static async Task RunAsync(
        AccessDbContext db,
        SeatEventsConsumer seatEvents,
        IFieldsQueries fields,
        IMatchesQueries matches,
        Guid ownerId,
        IReadOnlyList<Guid> playerIds,
        IReadOnlyList<(Guid MatchId, IReadOnlyList<Guid> Missed)> scanned,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var complexes = (await fields.GetComplexesOfOwnerAsync(ownerId, cancellationToken)).OrderBy(c => c.Id).ToList();
        foreach (var complex in complexes)
        {
            await StaffAsync(db, complex.Id, ScannerPhone, "Vüqar", StaffRole.Scanner, ownerId, now, cancellationToken);
        }

        await StaffAsync(db, complexes[0].Id, ManagerPhone, "Aynur", StaffRole.Manager, ownerId, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        // The players of a demo that nobody scanned should not be blocked by the next one. See also SettleAsync.
        await db.NoShows.Where(n => playerIds.Contains(n.PlayerId) && n.VoidedAt == null).ExecuteDeleteAsync(cancellationToken);

        var fieldIds = complexes.SelectMany(c => c.Fields).Select(f => f.Id).ToList();
        foreach (var match in await matches.FindRostersAsync(fieldIds, now.AddDays(-1), now.AddDays(90), cancellationToken))
        {
            if (match.EndsAt <= now)
            {
                continue;
            }

            await TicketsAsync(seatEvents, match, now, cancellationToken);
            if (match.EntryOpensAt <= now && playerIds.Contains(match.CaptainId))
            {
                await EnterAsync(
                    db, match, tickets => tickets.Where(t => t.PlayerId != match.CaptainId).Take(Entered), cancellationToken);
            }
        }

        foreach (var (matchId, missed) in scanned)
        {
            var match = (await matches.GetRosterAsync(matchId, cancellationToken))!;
            if (!await db.CheckIns.AnyAsync(c => c.MatchId == matchId, cancellationToken))
            {
                await TicketsAsync(seatEvents, match, match.StartsAt.AddDays(-1), cancellationToken);
                if (await db.Tickets.AnyAsync(t => t.MatchId == matchId && t.Status == TicketStatus.Issued, cancellationToken))
                {
                    await EnterAsync(db, match, tickets => tickets.Where(t => !missed.Contains(t.PlayerId)), cancellationToken);
                }
                else
                {
                    var complex = complexes.Single(c => c.Fields.Any(f => f.Id == match.FieldId));
                    await EnterByHandAsync(db, match, complex.Id, missed, cancellationToken);
                }
            }

            var known = await db.NoShows.Where(n => n.MatchId == matchId).Select(n => n.PlayerId).ToListAsync(cancellationToken);
            db.NoShows.AddRange(missed.Except(known).Select(p => new NoShow
            {
                MatchId = matchId, PlayerId = p, StartsAt = match.StartsAt, RecordedAt = match.EndsAt.AddHours(6),
            }));
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Before the seed step starts its host: that runs every check that is overdue, and the matches of a few demos together would block their
    /// players. A no-show that was taken back already is not written again and does not count.
    /// </summary>
    public static Task SettleAsync(AccessDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = now.ToUniversalTime();
        return db.Database.ExecuteSqlAsync($"""
            INSERT INTO access.no_shows (match_id, player_id, starts_at, recorded_at, voided_at)
            SELECT DISTINCT t.match_id, t.player_id, t.starts_at, {now}, {now} FROM access.tickets t
            WHERE t.booking_id::text LIKE {"5eed0000-0000-4000-c000-00%"} AND t.starts_at < {now.AddHours(-1)}
              AND NOT EXISTS (SELECT 1 FROM access.check_ins c
                              WHERE c.booking_id = t.booking_id AND c.player_id = t.player_id AND c.status = 'Confirmed')
            ON CONFLICT DO NOTHING
            """, cancellationToken);
    }

    private static async Task TicketsAsync(
        SeatEventsConsumer seatEvents, MatchRoster match, DateTimeOffset at, CancellationToken cancellationToken)
    {
        foreach (var seat in match.Seats)
        {
            await seatEvents.HandleAsync(new SeatTakenV1(
                Guid.NewGuid(), at, 1, seat.SeatId, match.MatchId, match.BookingId, seat.PlayerId, "Seed", match.FieldId,
                match.StartsAt, match.EndsAt, match.EntryOpensAt), cancellationToken);
        }
    }

    private static async Task StaffAsync(
        AccessDbContext db, Guid complexId, string phone, string name, StaffRole role, Guid ownerId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Somebody the owner has removed stays removed.
        if (await db.Staff.AnyAsync(s => s.ComplexId == complexId && s.Phone == phone, cancellationToken))
        {
            return;
        }

        var member = StaffMember.Add(complexId, phone, name, role, now);
        db.Staff.Add(member);
        db.StaffActions.Add(new StaffAction
        {
            Id = Guid.NewGuid(), StaffId = member.Id, OwnerId = ownerId, Action = StaffActionType.Added, At = now,
        });
    }

    /// <param name="who">Chooses from the good tickets of the match, by place.</param>
    private static async Task EnterAsync(
        AccessDbContext db, MatchRoster match, Func<IEnumerable<Ticket>, IEnumerable<Ticket>> who, CancellationToken cancellationToken)
    {
        if (await db.CheckIns.AnyAsync(c => c.BookingId == match.BookingId, cancellationToken))
        {
            return;
        }

        var tickets = await db.Tickets.AsNoTracking()
            .Where(t => t.MatchId == match.MatchId && t.Status == TicketStatus.Issued)
            .ToListAsync(cancellationToken);
        var staffId = await ScannerOfAsync(db, tickets[0].ComplexId, cancellationToken);
        foreach (var ticket in who(match.Seats.Select(s => tickets.Find(t => t.SeatId == s.SeatId)).OfType<Ticket>()))
        {
            var checkIn = CheckIn.Scan(ticket, staffId, isRepeat: false, match.EntryOpensAt);
            checkIn.Confirm(staffId, match.EntryOpensAt);
            db.CheckIns.Add(checkIn);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Players without a photo have no QR.</summary>
    private static async Task EnterByHandAsync(
        AccessDbContext db, MatchRoster match, Guid complexId, IReadOnlyList<Guid> missed, CancellationToken cancellationToken)
    {
        var staffId = await ScannerOfAsync(db, complexId, cancellationToken);
        foreach (var playerId in match.Seats.Select(s => s.PlayerId).Except(missed))
        {
            var entry = CheckIn.ByHand(
                match, complexId, playerId, staffId, ManualReason.Other, "Profildə şəkil yoxdur", isRepeat: false, match.EntryOpensAt);
            entry.Confirm(staffId, match.EntryOpensAt);
            db.CheckIns.Add(entry);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Task<Guid> ScannerOfAsync(AccessDbContext db, Guid complexId, CancellationToken cancellationToken) =>
        db.Staff.Where(s => s.ComplexId == complexId && s.Phone == ScannerPhone)
            .OrderByDescending(s => s.AddedAt).Select(s => s.Id).FirstAsync(cancellationToken);
}
