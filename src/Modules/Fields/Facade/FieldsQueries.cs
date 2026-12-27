using Common.Text;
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
        var now = clock.GetUtcNow();
        var complex = await db.Complexes.AsNoTracking()
            .Where(Complex.VisibleAt(now))
            .Where(c => c.Fields.Any(f => f.Id == fieldId))
            .Select(c => new { c.OwnerId, c.TimeZone, c.Hours })
            .SingleOrDefaultAsync(cancellationToken);
        if (complex is null)
        {
            return new FieldSlotQuote(SlotQuoteStatus.FieldNotFound, Guid.Empty, 0);
        }

        var prices = await db.HourPrices.AsNoTracking().Where(p => p.FieldId == fieldId).ToListAsync(cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(complex.TimeZone);
        var (status, price) = SlotPricing.Quote(zone, complex.Hours, prices, startsAt, endsAt);
        if (status == SlotQuoteStatus.Available && FreeHours.IsTooFarAhead(zone, complex.Hours, startsAt, now))
        {
            return new FieldSlotQuote(SlotQuoteStatus.TooFarAhead, complex.OwnerId, 0);
        }

        return new FieldSlotQuote(status, complex.OwnerId, price);
    }

    public async Task<FieldCard?> GetFieldCardAsync(Guid fieldId, CancellationToken cancellationToken)
    {
        // The coordinates are read here and not in SQL: PostGIS has no ST_X and ST_Y for geography.
        var row = await (from field in db.Fields.AsNoTracking()
                         join complex in db.Complexes on field.ComplexId equals complex.Id
                         where field.Id == fieldId
                         select new { complex.Id, field.Name, ComplexName = complex.Name, complex.Address, complex.District, complex.Location, field.Format, field.Indoor })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : new FieldCard(
            row.Id, row.Name, row.ComplexName, row.Address, row.District, row.Location.Y, row.Location.X, row.Format, row.Indoor);
    }

    public Task<IReadOnlyList<ComplexCard>> GetComplexesOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        CardsAsync(db.Complexes.Where(c => c.OwnerId == ownerId), cancellationToken);

    public Task<IReadOnlyList<ComplexCard>> GetComplexesAsync(
        IReadOnlyCollection<Guid> complexIds, CancellationToken cancellationToken) =>
        CardsAsync(db.Complexes.Where(c => complexIds.Contains(c.Id)), cancellationToken);

    public async Task<FieldStats> GetStatsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = now.ToUniversalTime();
        var before = BakuTime.MonthBefore(now);

        // The row knows only the last hiding, so the past comes from the log. A complex gets all its fields when it is created.
        var activeBefore = db.Complexes
            .Where(c => c.CreatedAt <= before)
            .Where(c => !db.AdminActions
                .Where(a => a.ComplexId == c.Id && a.At <= before
                    && (a.Action == AdminActionType.ComplexHidden || a.Action == AdminActionType.ComplexShown))
                .OrderByDescending(a => a.At)
                .Take(1)
                .Any(a => a.Action == AdminActionType.ComplexHidden && (a.HiddenUntil == null || a.HiddenUntil > before)));

        return new FieldStats(
            await db.Complexes.Where(Complex.VisibleAt(now)).SelectMany(c => c.Fields).CountAsync(cancellationToken),
            await activeBefore.SelectMany(c => c.Fields).CountAsync(cancellationToken),
            await db.Applications.CountAsync(a => a.Status == ApplicationStatus.Submitted, cancellationToken));
    }

    private static async Task<IReadOnlyList<ComplexCard>> CardsAsync(
        IQueryable<Complex> complexes, CancellationToken cancellationToken) =>
        await complexes.AsNoTracking()
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new ComplexCard(
                c.Id, c.Name, c.Address, c.Fields.OrderBy(f => f.Name).Select(f => new ComplexField(f.Id, f.Name)).ToList()))
            .ToListAsync(cancellationToken);
}
