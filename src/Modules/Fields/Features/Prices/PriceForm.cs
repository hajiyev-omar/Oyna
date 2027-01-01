using System.ComponentModel;
using System.Globalization;
using Common.Identity;
using Common.Validation;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Fields.Features.Prices;

internal static class PriceRoutes
{
    public const string Prices = "owner/complexes/{complexId:guid}/prices";

    public static RouteHandlerBuilder ForOwners(this RouteHandlerBuilder route) =>
        route
            .WithTags("Owner: prices")
            .RequireAuthorization(Policies.Owner)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>With everything the prices need. Null for a complex of somebody else, as if it did not exist.</summary>
    public static Task<Complex?> FindOwnAsync(
        this FieldsDbContext db, Guid complexId, Guid ownerId, CancellationToken cancellationToken) =>
        db.Complexes.AsNoTracking()
            .Include(c => c.Hours)
            .Include(c => c.Fields).ThenInclude(f => f.Prices)
            .SingleOrDefaultAsync(c => c.Id == complexId && c.OwnerId == ownerId, cancellationToken);
}

/// <param name="Day">The working day: 01:00 belongs to the evening before.</param>
/// <param name="To">24:00 is the end of the day; up to 06:00 is the next one.</param>
internal sealed record CellDto(
    string? Day, string? From, string? To, [property: Description("Whole AZN in qəpik; null is not for sale")] long? PricePerHourMinor = null)
{
    public static CellDto Of(PriceCell cell) => new(cell.Day.ToString(), FromText(cell.FromMinute), LocalHours.Format(cell.ToMinute), cell.PricePerHourMinor);

    /// <summary>A cell can begin at midnight: "00:00", while one that ends there says "24:00".</summary>
    public static string FromText(int minute) => LocalHours.Format(minute >= LocalHours.Day ? minute - LocalHours.Day : minute);

    /// <summary>Null when a cell is not a day and a time of this complex, or the grid is wrong.</summary>
    public static IReadOnlyList<PriceCell>? Parse(IReadOnlyCollection<OpeningHours> hours, IReadOnlyCollection<CellDto> cells)
    {
        var parsed = new List<PriceCell>();
        foreach (var cell in cells)
        {
            if (ExactEnum.Parse<DayOfWeek>(cell.Day) is not { } day || PriceGrid.ParseTime(hours, day, cell.From, cell.To) is not var (from, to))
            {
                return null;
            }

            parsed.Add(new PriceCell(day, from, to, cell.PricePerHourMinor));
        }

        return PriceGrid.IsValid(hours, parsed) ? parsed : null;
    }
}

internal sealed record PricesResponse(IReadOnlyList<PricesResponse.FieldPrices> Fields)
{
    internal sealed record FieldPrices(Guid Id, string Name, string Format, int Capacity, int Version, IReadOnlyList<Cell> Cells);

    internal sealed record Cell(string Day, string From, string To, long? PricePerHourMinor, bool IsOpen);

    public static PricesResponse Of(Complex complex) => new(
    [
        .. complex.Fields.OrderBy(f => f.Position).Select(f => new FieldPrices(
            f.Id, f.Name, f.Format, CapacityOf(f.Format), f.PricesVersion,
            [
                .. PriceGrid.Table(complex.Hours, f.Prices).Select(c => new Cell(
                    c.Cell.Day.ToString(), CellDto.FromText(c.Cell.FromMinute), LocalHours.Format(c.Cell.ToMinute), c.Cell.PricePerHourMinor, c.IsOpen)),
            ])),
    ]);

    private static int CapacityOf(string format) => 2 * int.Parse(format.AsSpan(0, format.IndexOf('x')), CultureInfo.InvariantCulture);
}
