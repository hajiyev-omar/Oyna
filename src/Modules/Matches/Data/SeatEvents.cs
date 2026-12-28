using Matches.Contracts;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Matches.Data;

internal static class SeatEvents
{
    /// <summary>
    /// Tells about every seat that is being taken or given up in this change, whoever did it. Before SaveChanges: afterwards
    /// nobody knows what has changed.
    /// </summary>
    public static async Task PublishSeatsAsync(this IDbContextOutbox<MatchesDbContext> outbox, Match match)
    {
        foreach (var entry in outbox.DbContext.ChangeTracker.Entries<Seat>().ToList())
        {
            var seat = entry.Entity;
            if (entry.State == EntityState.Added && seat.IsTaken)
            {
                await outbox.PublishAsync(new SeatTakenV1(
                    Guid.NewGuid(), seat.CreatedAt, match.Version, seat.Id, match.Id, match.BookingId, seat.PlayerId,
                    seat.Source.ToString(), match.FieldId, match.StartsAt, match.EndsAt, match.EntryOpensAt));
            }
            else if (entry.State == EntityState.Modified && !seat.IsTaken
                     && entry.Property(s => s.Status).OriginalValue == SeatStatus.Taken)
            {
                await outbox.PublishAsync(new SeatReleasedV1(
                    Guid.NewGuid(), seat.EndedAt!.Value, match.Version, seat.Id, match.Id, match.BookingId, seat.PlayerId,
                    ReasonOf(seat.Status), match.FieldId, match.StartsAt, match.EndsAt, match.EntryOpensAt));
            }
        }
    }

    private static string ReasonOf(SeatStatus status) => status == SeatStatus.Released ? "Cancelled" : status.ToString();
}
