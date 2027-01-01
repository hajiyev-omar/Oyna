using Common.Data;
using Fields.Contracts;
using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Matches.Consumers;

/// <summary>
/// A match copies its field. When the complex gets another name or address, the players of coming matches have to go to the new one. Read
/// again under the lock of the field, so the order of the messages does not matter. The format and the roof cannot change while there are
/// coming matches, and a match that is over keeps what it was.
/// </summary>
internal sealed class FieldDetailsConsumer(MatchesDbContext db, IFieldsQueries fields, TimeProvider clock)
{
    public async Task HandleAsync(FieldDetailsChangedV1 message, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.LockFieldAsync(message.FieldId, cancellationToken);
        if (await fields.GetFieldCardAsync(message.FieldId, cancellationToken) is not { } card)
        {
            return;
        }

        var (now, location) = (clock.GetUtcNow(), new Point(card.Longitude, card.Latitude) { SRID = 4326 });
        await db.Matches
            .Where(m => m.FieldId == message.FieldId && m.Status == MatchStatus.Active && m.EndsAt > now)
            .ExecuteUpdateAsync(set => set
                .SetProperty(m => m.FieldName, card.Name)
                .SetProperty(m => m.ComplexName, card.ComplexName)
                .SetProperty(m => m.Address, card.Address)
                .SetProperty(m => m.District, card.District)
                .SetProperty(m => m.Location, location), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
