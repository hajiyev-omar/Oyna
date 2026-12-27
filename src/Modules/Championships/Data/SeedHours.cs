using Bookings.Contracts;
using Championships.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Championships.Data;

/// <summary>
/// Hours for the games of the seed: free in Bookings and for the teams, on the two 5x5 fields that a booking shown live does not need.
/// </summary>
internal sealed class SeedHours
{
    private const int DaysBack = 100;
    private const int DaysAhead = 30;

    /// <summary>The oldest match of the seed of Bookings.</summary>
    private const int DaysOfMatches = 9;

    /// <summary>Yasamal Arena №1 and Nəsimi Park №2.</summary>
    private static readonly Guid[] FieldIds =
        [Guid.Parse("5eed0000-0000-4000-8000-000000000101"), Guid.Parse("5eed0000-0000-4000-8000-000000000202")];

    /// <summary>Per field. The seed of Bookings puts its matches there again on later days.</summary>
    private static readonly int[][] HoursOfMatches = [[21], [12, 14, 16, 18, 19, 20]];

    /// <summary>The evening first. 20:00 and 19:00 on the first field are kept free by the seed of Bookings.</summary>
    private static readonly int[] Hours = [20, 19, 21, 22, 18, 17, 16, 15, 14, 13, 12, 11, 10, 23, 9, 8];

    private readonly List<(Guid Who, DateTimeOffset StartsAt, DateTimeOffset EndsAt)> _busy;
    private readonly IFieldsQueries _fields;
    private readonly DateOnly _today;

    private SeedHours(IFieldsQueries fields, DateOnly today, List<(Guid, DateTimeOffset, DateTimeOffset)> busy) =>
        (_fields, _today, _busy) = (fields, today, busy);

    public static async Task<SeedHours> LoadAsync(
        ChampionshipsDbContext db, IFieldsQueries fields, IBookingsQueries bookings, DateOnly today, CancellationToken cancellationToken)
    {
        var (from, to) = (BakuTime.DayStart(today.AddDays(-DaysBack)), BakuTime.DayStart(today.AddDays(DaysAhead)));
        var booked = await bookings.GetBusyPeriodsAsync(FieldIds, from, to, cancellationToken);
        // A run that broke off can have left games without their bookings.
        var games = await db.Games.AsNoTracking().ToListAsync(cancellationToken);
        var teams = await db.TeamTimes.AsNoTracking().ToListAsync(cancellationToken);
        return new SeedHours(fields, today,
        [
            .. booked.Select(b => (b.FieldId, b.StartsAt, b.EndsAt)),
            .. games.SelectMany(g => g.Times).Select(s => (s.FieldId, s.StartsAt, s.EndsAt)),
            .. teams.Select(t => (t.TeamId, new DateTimeOffset(t.Period.LowerBound), new DateTimeOffset(t.Period.UpperBound))),
        ]);
    }

    /// <summary>The first free hour on these days, taken at once. Null when there is none.</summary>
    /// <param name="days">In the order of the wish.</param>
    /// <param name="teamIds">Everybody who may play then.</param>
    public async Task<GameSlot?> TakeAsync(IEnumerable<DateOnly> days, IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken)
    {
        foreach (var (day, hour, field) in from day in days
                                           from hour in Hours
                                           from field in Enumerable.Range(0, FieldIds.Length)
                                           where day < _today.AddDays(-DaysOfMatches) || !HoursOfMatches[field].Contains(hour)
                                           select (day, hour, field))
        {
            var startsAt = BakuTime.DayStart(day).AddHours(hour);
            var endsAt = startsAt.AddMinutes(GameSlot.Minutes);
            if (_busy.Any(b => (b.Who == FieldIds[field] || teamIds.Contains(b.Who)) && b.StartsAt < endsAt && startsAt < b.EndsAt)
                || await _fields.GetFieldCardAsync(FieldIds[field], cancellationToken) is not { } card
                || (await _fields.GetSlotQuoteAsync(FieldIds[field], startsAt, endsAt, cancellationToken)).Status != SlotQuoteStatus.Available)
            {
                continue;
            }

            _busy.AddRange(teamIds.Append(FieldIds[field]).Select(who => (who, startsAt, endsAt)));
            return new GameSlot(FieldIds[field], card.Name, card.ComplexName, startsAt, endsAt);
        }

        return null;
    }
}
