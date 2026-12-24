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
internal sealed record FieldItem(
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
                    From = field.Prices.Min(p => (long?)p.PricePerHourMinor) ?? 0,
                    To = field.Prices.Max(p => (long?)p.PricePerHourMinor) ?? 0,
                    PhotoIds = complex.Photos.OrderBy(p => p.Position).Select(p => p.Id).ToList(),
                })
            .ToDictionaryAsync(r => r.field.Id, cancellationToken);

        return [.. ids.Select(id => rows[id]).Select(r => new FieldItem(
            r.field.Id,
            r.field.Name,
            new ComplexInfo(
                r.complex.Id, r.complex.Name, r.complex.Address, r.complex.District,
                r.complex.Location.Y, r.complex.Location.X, r.complex.Amenities),
            r.field.Format,
            r.field.Surface,
            r.field.Indoor,
            r.field.LengthMeters,
            r.field.WidthMeters,
            r.From,
            r.To,
            r.PhotoIds))];
    }
}
