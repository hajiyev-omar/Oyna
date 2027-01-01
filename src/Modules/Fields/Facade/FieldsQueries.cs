using Bookings.Contracts;
using Common.Text;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fields.Facade;

internal sealed class FieldsQueries(FieldsDbContext db, IBookingsQueries bookings, TimeProvider clock) : IFieldsQueries
{
    public async Task<FieldSlotQuote> GetSlotQuoteAsync(
        Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var complex = await db.Complexes.AsNoTracking()
            .Where(Complex.VisibleAt(now))
            .Where(c => c.Fields.Any(f => f.Id == fieldId && f.IsActive))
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

    public Task<IReadOnlyList<ComplexCard>> GetVisibleComplexesAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        CardsAsync(db.Complexes.Where(Complex.VisibleAt(now.ToUniversalTime())), cancellationToken);

    public async Task<ComplexLoad> GetLoadAsync(
        IReadOnlyCollection<Guid> complexIds, string format, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = BakuTime.DateOf(now);
        var (first, last) = (from > today ? from : today, today.AddDays(FreeHours.MaxDaysAhead));
        last = to < last ? to : last;

        var complexes = await db.Complexes.AsNoTracking()
            .Where(c => complexIds.Contains(c.Id))
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new { Complex = c, c.Hours, FieldIds = c.Fields.Where(f => f.Format == format && f.IsActive && f.Prices.Any()).Select(f => f.Id).ToList() })
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var fieldIds = complexes.SelectMany(c => c.FieldIds).ToList();

        // A working day can last until 06:00 of the next one.
        var busy = first > last || fieldIds.Count == 0 ? [] : await bookings.GetBusyPeriodsAsync(
            fieldIds, BakuTime.DayStart(first), BakuTime.DayStart(last.AddDays(2)), cancellationToken);
        var ofField = busy.ToLookup(b => b.FieldId);

        return new ComplexLoad(
            first > last ? null : last,
            [
                .. complexes.Select(c => new LoadedComplex(
                    c.Complex.Id,
                    c.Complex.Name,
                    c.Complex.IsHiddenAt(now),
                    c.FieldIds.Count > 0,
                    FullHours.Of(
                        TimeZoneInfo.FindSystemTimeZoneById(c.Complex.TimeZone),
                        c.Hours,
                        [.. c.FieldIds.Select(id => ofField[id].ToList())],
                        first,
                        last,
                        now))),
            ]);
    }

    public async Task<ComplexSchedule?> GetScheduleAsync(
        Guid complexId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var complex = await db.Complexes.AsNoTracking()
            .Include(c => c.Hours).Include(c => c.Fields).ThenInclude(f => f.Prices)
            .AsSplitQuery()
            .SingleOrDefaultAsync(c => c.Id == complexId, cancellationToken);
        if (complex is null)
        {
            return null;
        }

        var history = await HistoryAsync(complex, from.AddDays(-1), cancellationToken);
        var days = history.Days;
        List<DateOnly> dates = [.. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays)];
        return new ComplexSchedule(
            complex.Id, complex.Name, complex.TimeZone,
            [.. dates.Select(days.Of)],
            [
                .. complex.Fields.OrderBy(f => f.Position).Select(f => new ScheduleField(
                    f.Id, f.Name, f.Format,
                    [.. dates.SelectMany(date => days.NotForSale(date, history.IsForSaleOn(f, date) ? history.PricesOn(f, date) : []))],
                    f.IsActive)),
            ],
            history.ExactSince);
    }

    /// <summary>A day needs the lines since it was: the first one says what was there before.</summary>
    /// <param name="first">Of the days that will be asked for. A day begins when the night of the one before is over.</param>
    private async Task<ComplexHistory> HistoryAsync(Complex complex, DateOnly first, CancellationToken cancellationToken)
    {
        var (since, fieldIds) = (BakuTime.DayStart(first), complex.Fields.Select(f => f.Id).ToList());
        return new ComplexHistory(
            complex,
            await db.OwnerActions.AsNoTracking()
                .Where(a => a.ComplexId == complex.Id && a.At >= since && ComplexHistory.Actions.Contains(a.Action))
                .ToListAsync(cancellationToken),
            await db.PriceChanges.AsNoTracking()
                .Where(c => fieldIds.Contains(c.FieldId) && c.At >= since)
                .ToListAsync(cancellationToken));
    }

    public async Task<DateOnly> GetWorkingDayAsync(Guid complexId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var complex = await db.Complexes.AsNoTracking().Include(c => c.Hours).SingleAsync(c => c.Id == complexId, cancellationToken);
        return (await HistoryAsync(complex, BakuTime.DateOf(at).AddDays(-1), cancellationToken)).Days.At(at);
    }

    public async Task<WeeklySlots?> GetWeeklySlotsAsync(
        Guid fieldId, DateTimeOffset startsAt, int minutes, int weeks, CancellationToken cancellationToken)
    {
        var complex = await db.Complexes.AsNoTracking()
            .Where(c => c.Fields.Any(f => f.Id == fieldId))
            .Select(c => new { c.OwnerId, c.TimeZone, c.Hours, c.Fields.Single(f => f.Id == fieldId).IsActive })
            .SingleOrDefaultAsync(cancellationToken);
        if (complex is null)
        {
            return null;
        }

        var prices = await db.HourPrices.AsNoTracking().Where(p => p.FieldId == fieldId).ToListAsync(cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(complex.TimeZone);
        var first = TimeZoneInfo.ConvertTime(startsAt, zone).DateTime;
        return new WeeklySlots(complex.OwnerId,
        [
            .. Enumerable.Range(0, weeks).Select(week =>
            {
                var local = first.AddDays(7 * week);
                var start = new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
                var end = start.AddMinutes(minutes);
                var (isOpen, price) = SlotPricing.Look(zone, complex.Hours, prices, start, end);
                return new WeeklySlot(start, end, isOpen, price);
            }),
        ],
        complex.IsActive);
    }

    public async Task<FieldStats> GetStatsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = now.ToUniversalTime();
        var before = BakuTime.MonthBefore(now);

        // The row knows only the last hiding, so the past comes from the log.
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
            await activeBefore.SelectMany(c => c.Fields).CountAsync(f => f.CreatedAt <= before, cancellationToken),
            await db.Applications.CountAsync(a => a.Status == ApplicationStatus.Submitted, cancellationToken),
            await db.ComplexChanges.CountAsync(c => c.Status == ChangeStatus.Waiting, cancellationToken));
    }

    private static async Task<IReadOnlyList<ComplexCard>> CardsAsync(
        IQueryable<Complex> complexes, CancellationToken cancellationToken) =>
        await complexes.AsNoTracking()
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new ComplexCard(
                c.Id, c.Name, c.Address, c.Fields.OrderBy(f => f.Name).Select(f => new ComplexField(f.Id, f.Name, f.Format, f.Position, f.IsActive)).ToList()))
            .ToListAsync(cancellationToken);
}
