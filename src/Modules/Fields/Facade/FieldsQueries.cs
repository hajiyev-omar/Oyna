using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fields.Facade;

internal sealed class FieldsQueries(FieldsDbContext db, TimeProvider clock) : IFieldsQueries
{
    public async Task<FieldSlotQuote> GetSlotQuoteAsync(
        Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        var complex = await db.Complexes.AsNoTracking()
            .Where(Complex.VisibleAt(clock.GetUtcNow()))
            .Where(c => c.Fields.Any(f => f.Id == fieldId))
            .Select(c => new { c.OwnerId, c.TimeZone, c.Hours })
            .SingleOrDefaultAsync(cancellationToken);
        if (complex is null)
        {
            return new FieldSlotQuote(SlotQuoteStatus.FieldNotFound, Guid.Empty, 0);
        }

        var prices = await db.HourPrices.AsNoTracking().Where(p => p.FieldId == fieldId).ToListAsync(cancellationToken);
        var (status, price) = SlotPricing.Quote(
            TimeZoneInfo.FindSystemTimeZoneById(complex.TimeZone), complex.Hours, prices, startsAt, endsAt);
        return new FieldSlotQuote(status, complex.OwnerId, price);
    }

    public async Task<FieldCard?> GetFieldCardAsync(Guid fieldId, CancellationToken cancellationToken) =>
        await (from field in db.Fields.AsNoTracking()
               join complex in db.Complexes on field.ComplexId equals complex.Id
               where field.Id == fieldId
               select new FieldCard(
                   field.Name, complex.Name, complex.Address, complex.District,
                   complex.Location.Y, complex.Location.X, field.Format, field.Indoor))
            .SingleOrDefaultAsync(cancellationToken);
}
