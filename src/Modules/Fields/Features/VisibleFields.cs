using Fields.Data;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fields.Features;

internal sealed record ComplexInfo(
    Guid Id,
    string Name,
    string Address,
    string District,
    double Latitude,
    double Longitude,
    IReadOnlyList<string> Amenities);

/// <summary>A bookable field. <see cref="Id"/> is the <c>fieldId</c> of POST /bookings/holds.</summary>
internal record FieldItem(
    Guid Id,
    string Name,
    ComplexInfo Complex,
    string Format,
    string Surface,
    bool Indoor,
    int? LengthMeters,
    int? WidthMeters,
    long PriceFromMinor,
    long PriceToMinor,
    IReadOnlyList<Guid> PhotoIds);

internal static class VisibleFields
{
    /// <summary>Of a complex that is not hidden, switched on and with a price in the opening hours.</summary>
    public static IQueryable<Field> ForPlayers(this FieldsDbContext db, DateTimeOffset now) =>
        db.Fields.AsNoTracking()
            .Where(f => f.IsActive && db.Complexes.Where(Complex.VisibleAt(now)).Any(c => c.Id == f.ComplexId))
            .Where(f => f.Prices.Any(p => db.OpeningHours.Any(
                h => h.ComplexId == f.ComplexId && h.Day == p.Day && p.FromMinute < h.ClosesAt && h.OpensAt < p.ToMinute)));

    /// <summary>The caller has already checked that these fields are visible.</summary>
    public static async Task<List<FieldItem>> LoadAsync(
        FieldsDbContext db, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var rows = await (
                from field in db.Fields.AsNoTracking()
                join complex in db.Complexes.AsNoTracking() on field.ComplexId equals complex.Id
                where ids.Contains(field.Id)
                select new
                {
                    field,
                    complex,
                    field.Prices,
                    complex.Hours,
                    PhotoIds = complex.Photos.OrderBy(p => p.Position).Select(p => p.Id).ToList(),
                })
            .AsSplitQuery()
            .ToDictionaryAsync(r => r.field.Id, cancellationToken);

        return [.. ids.Select(id => rows[id]).Select(r => (Row: r, Prices: PriceGrid.InHours(r.Hours, r.Prices))).Select(x => new FieldItem(
            x.Row.field.Id,
            x.Row.field.Name,
            new ComplexInfo(
                x.Row.complex.Id, x.Row.complex.Name, x.Row.complex.Address, x.Row.complex.District,
                x.Row.complex.Location.Y, x.Row.complex.Location.X, x.Row.complex.Amenities),
            x.Row.field.Format,
            x.Row.field.Surface,
            x.Row.field.Indoor,
            x.Row.field.LengthMeters,
            x.Row.field.WidthMeters,
            x.Prices.Select(p => p.PricePerHourMinor).DefaultIfEmpty().Min(),
            x.Prices.Select(p => p.PricePerHourMinor).DefaultIfEmpty().Max(),
            x.Row.PhotoIds))];
    }
}
