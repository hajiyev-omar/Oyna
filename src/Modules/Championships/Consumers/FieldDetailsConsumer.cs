using Championships.Data;
using Championships.Domain;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Consumers;

/// <summary>
/// Coming games get the new names of their field. Read again under the lock of the championship, where the plan of a game copies them too,
/// so the order of the messages does not matter.
/// </summary>
internal sealed class FieldDetailsConsumer(ChampionshipsDbContext db, GameStore games, IFieldsQueries fields)
{
    public async Task HandleAsync(FieldDetailsChangedV1 message, CancellationToken cancellationToken)
    {
        var championships = await db.Championships.AsNoTracking()
            .Where(c => c.ComplexIds.Contains(message.ComplexId)
                && c.Status != ChampionshipStatus.Finished && c.Status != ChampionshipStatus.Cancelled)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);
        foreach (var id in championships)
        {
            await games.ChangeAsync(id, async (tournament, now) =>
            {
                if (await fields.GetFieldCardAsync(message.FieldId, cancellationToken) is { } card)
                {
                    tournament.RenameField(message.FieldId, card.Name, card.ComplexName, now);
                }

                return Result.Success();
            }, cancellationToken);
            db.ChangeTracker.Clear();
        }
    }
}
