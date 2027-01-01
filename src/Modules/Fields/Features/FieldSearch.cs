using Bookings.Contracts;
using Common.Text;
using Fields.Data;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Settings.Contracts;

namespace Fields.Features;

/// <param name="Time">On the clock of the field.</param>
/// <param name="PriceMinor">Price of 60 minutes from here.</param>
internal sealed record HourSlot(DateTimeOffset StartsAt, string Time, long PriceMinor, string Status);

/// <param name="LowestPriceMinor">Among the hours that match the filter.</param>
/// <param name="Hours">Null without a date; otherwise the whole day.</param>
internal sealed record FieldMatch(
    Guid FieldId,
    Guid ComplexId,
    string ComplexName,
    double Latitude,
    double Longitude,
    double? DistanceMeters,
    long LowestPriceMinor,
    IReadOnlyList<HourSlot>? Hours);

/// <summary>
/// Finds fields for the list and the map, and the hours of a day. Text, hours, order and pages are done in memory over
/// all visible fields: right for hundreds of fields, to be moved to SQL when there are about a thousand.
/// </summary>
internal sealed class FieldSearch(FieldsDbContext db, IBookingsQueries bookings, ISettingsQueries settings)
{
    /// <summary>Everything that matches: nearest first, without a location by district.</summary>
    public async Task<List<FieldMatch>> FindAsync(FieldFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = await CandidatesAsync(filter, now, cancellationToken);
        var fieldIds = candidates.Select(c => c.FieldId).ToList();
        var prices = (await db.HourPrices.AsNoTracking()
                .Where(p => fieldIds.Contains(p.FieldId))
                .ToListAsync(cancellationToken))
            .ToLookup(p => p.FieldId);

        var complexIds = candidates.Select(c => c.ComplexId).Distinct().ToList();
        var hours = (await db.OpeningHours.AsNoTracking()
                .Where(h => complexIds.Contains(h.ComplexId))
                .ToListAsync(cancellationToken))
            .ToLookup(h => h.ComplexId);

        var matches = filter.Date is { } date
            ? await WithHoursAsync(candidates, hours, prices, filter, date, now, cancellationToken)
            : WithoutDate(candidates, hours, prices, filter);

        return
        [
            .. matches
                .OrderBy(m => m.Candidate.Distance)
                .ThenBy(m => NameText.Fold(m.Candidate.District), StringComparer.Ordinal)
                .ThenBy(m => NameText.Fold(m.Candidate.ComplexName), StringComparer.Ordinal)
                .ThenBy(m => m.Candidate.ComplexId)
                .ThenBy(m => m.Candidate.Position)
                .Select(m => new FieldMatch(
                    m.Candidate.FieldId,
                    m.Candidate.ComplexId,
                    m.Candidate.ComplexName,
                    m.Candidate.Location.Y,
                    m.Candidate.Location.X,
                    m.Candidate.Distance,
                    m.LowestPrice,
                    m.Hours)),
        ];
    }

    /// <summary>The caller has already checked that the field is visible.</summary>
    public async Task<List<HourSlot>> HoursAsync(
        Guid fieldId,
        string timeZone,
        IReadOnlyCollection<OpeningHours> hours,
        DateOnly date,
        DateTimeOffset now,
        int minLeadMinutes,
        CancellationToken cancellationToken)
    {
        var prices = await db.HourPrices.AsNoTracking().Where(p => p.FieldId == fieldId).ToListAsync(cancellationToken);
        var starts = FreeHours.Starts(
            TimeZoneInfo.FindSystemTimeZoneById(timeZone), hours, prices, date, now.AddMinutes(minLeadMinutes));
        var busy = await BusyAsync([(fieldId, starts)], cancellationToken);
        return [.. starts.Select(s => ToSlot(s, busy[fieldId]))];
    }

    private async Task<List<Candidate>> CandidatesAsync(
        FieldFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var complexes = db.Complexes.AsNoTracking();
        if (filter.ComplexId is { } complexId)
        {
            complexes = complexes.Where(c => c.Id == complexId);
        }

        if (filter.Amenities.Count > 0)
        {
            var amenities = filter.Amenities.ToList();
            complexes = complexes.Where(c => amenities.All(a => c.Amenities.Contains(a)));
        }

        var fields = db.ForPlayers(now);
        if (filter.Format is { } format)
        {
            fields = fields.Where(f => f.Format == format);
        }

        if (filter.Indoor is { } indoor)
        {
            fields = fields.Where(f => f.Indoor == indoor);
        }

        var here = filter.Location is { } at ? new Point(at.Longitude, at.Latitude) { SRID = 4326 } : null;
        var rows =
            from complex in complexes
            join field in fields on complex.Id equals field.ComplexId
            select new { complex, field };

        // geography, so the distance is in metres.
        var candidates = here is null
            ? rows.Select(r => new Candidate(
                r.field.Id, r.field.Position, r.complex.Id, r.complex.Name, r.complex.District, r.complex.TimeZone,
                r.complex.Location, null))
            : rows.Select(r => new Candidate(
                r.field.Id, r.field.Position, r.complex.Id, r.complex.Name, r.complex.District, r.complex.TimeZone,
                r.complex.Location, r.complex.Location.Distance(here)));

        return [.. (await candidates.ToListAsync(cancellationToken)).Where(c => filter.MatchesText(c.ComplexName, c.District))];
    }

    private static List<Match> WithoutDate(
        List<Candidate> candidates, ILookup<Guid, OpeningHours> hours, ILookup<Guid, HourPrice> prices, FieldFilter filter) =>
    [
        .. from candidate in candidates
           let matching = PriceGrid.InHours([.. hours[candidate.ComplexId]], prices[candidate.FieldId]).Select(p => p.PricePerHourMinor).Where(filter.MatchesPrice).ToList()
           where matching.Count > 0 || !filter.HasPrice
           select new Match(candidate, matching.DefaultIfEmpty().Min(), null),
    ];

    private async Task<List<Match>> WithHoursAsync(
        List<Candidate> candidates,
        ILookup<Guid, OpeningHours> hours,
        ILookup<Guid, HourPrice> prices,
        FieldFilter filter,
        DateOnly date,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var earliest = now.AddMinutes((await settings.GetCurrentAsync(cancellationToken)).MinLeadMinutes);

        var days = candidates.ToDictionary(c => c.FieldId, c => FreeHours.Starts(
            TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone),
            [.. hours[c.ComplexId]],
            [.. prices[c.FieldId]],
            date,
            earliest));
        var busy = await BusyAsync([.. days.Select(d => (d.Key, d.Value))], cancellationToken);

        var matches = new List<Match>();
        foreach (var candidate in candidates)
        {
            var starts = days[candidate.FieldId];
            var taken = busy[candidate.FieldId].ToList();
            var matching = starts
                .Where(s => filter.MatchesTime(s) && filter.MatchesPrice(s.PriceMinor) && s.IsFree(taken))
                .ToList();
            if (matching.Count > 0)
            {
                matches.Add(new Match(
                    candidate, matching.Min(s => s.PriceMinor), [.. starts.Select(s => ToSlot(s, taken))]));
            }
        }

        return matches;
    }

    /// <summary>One read of Bookings for all fields.</summary>
    private async Task<ILookup<Guid, BusyPeriod>> BusyAsync(
        IReadOnlyList<(Guid FieldId, List<HourStart> Starts)> days, CancellationToken cancellationToken)
    {
        var open = days.Where(d => d.Starts.Count > 0).ToList();
        IReadOnlyList<BusyPeriod> busy = open.Count == 0
            ? []
            : await bookings.GetBusyPeriodsAsync(
                [.. open.Select(d => d.FieldId)],
                open.Min(d => d.Starts[0].StartsAt),
                open.Max(d => d.Starts[^1].EndsAt),
                cancellationToken);
        return busy.ToLookup(b => b.FieldId);
    }

    private static HourSlot ToSlot(HourStart start, IEnumerable<BusyPeriod> busy) => new(
        start.StartsAt,
        start.Time,
        start.PriceMinor,
        (start.IsFree(busy) ? HourStatus.Free : HourStatus.Taken).ToString());

    private sealed record Candidate(
        Guid FieldId,
        int Position,
        Guid ComplexId,
        string ComplexName,
        string District,
        string TimeZone,
        Point Location,
        double? Distance);

    private sealed record Match(Candidate Candidate, long LowestPrice, IReadOnlyList<HourSlot>? Hours);
}
