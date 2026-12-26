using Access.Consumers;
using Access.Domain;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Access.Data;

/// <summary>
/// Staff of the seeded complexes, tickets for all their matches that are not over (also for those made before tickets existed),
/// and a few entries in a match that is open for entry now.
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

        // The players of a demo that nobody scanned should not be blocked by the next one.
        await db.NoShows.Where(n => playerIds.Contains(n.PlayerId)).ExecuteDeleteAsync(cancellationToken);

        var fieldIds = complexes.SelectMany(c => c.Fields).Select(f => f.Id).ToList();
        foreach (var match in await matches.FindRostersAsync(fieldIds, now.AddDays(-1), now.AddDays(90), cancellationToken))
        {
            if (match.EndsAt <= now)
            {
                continue;
            }

            foreach (var seat in match.Seats)
            {
                await seatEvents.HandleAsync(new SeatTakenV1(
                    Guid.NewGuid(), now, 1, seat.SeatId, match.MatchId, match.BookingId, seat.PlayerId, "Seed", match.FieldId,
                    match.StartsAt, match.EndsAt, match.EntryOpensAt), cancellationToken);
            }

            if (match.EntryOpensAt <= now && playerIds.Contains(match.CaptainId))
            {
                await EnterAsync(db, match, now, cancellationToken);
            }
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

    private static async Task EnterAsync(AccessDbContext db, MatchRoster match, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.CheckIns.AnyAsync(c => c.BookingId == match.BookingId, cancellationToken))
        {
            return;
        }

        var tickets = await db.Tickets.AsNoTracking()
            .Where(t => t.MatchId == match.MatchId && t.Status == TicketStatus.Issued && t.PlayerId != match.CaptainId)
            .ToListAsync(cancellationToken);
        var staffId = await db.Staff.Where(s => s.ComplexId == tickets[0].ComplexId && s.Phone == ScannerPhone)
            .OrderByDescending(s => s.AddedAt).Select(s => s.Id).FirstAsync(cancellationToken);
        foreach (var ticket in match.Seats.Select(s => tickets.Find(t => t.SeatId == s.SeatId)).OfType<Ticket>().Take(Entered))
        {
            var checkIn = CheckIn.Scan(ticket, staffId, isRepeat: false, match.EntryOpensAt);
            checkIn.Confirm(staffId, match.EntryOpensAt);
            db.CheckIns.Add(checkIn);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
