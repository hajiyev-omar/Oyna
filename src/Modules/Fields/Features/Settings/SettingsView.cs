using System.ComponentModel;
using Bookings.Contracts;
using Fields.Data;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;

namespace Fields.Features.Settings;

/// <param name="Changed">Name, Address, District, Location or Photos.</param>
internal record WaitingChangeDto(
    Guid Id,
    DateTimeOffset SentAt,
    IReadOnlyList<string> Changed,
    string Name,
    string Address,
    string District,
    double Latitude,
    double Longitude,
    IReadOnlyList<Guid> PhotoIds);

internal sealed record RejectedChangeDto(
    Guid Id,
    DateTimeOffset SentAt,
    IReadOnlyList<string> Changed,
    string Name,
    string Address,
    string District,
    double Latitude,
    double Longitude,
    IReadOnlyList<Guid> PhotoIds,
    string Reason,
    DateTimeOffset RejectedAt);

internal sealed record SettingsField(
    Guid Id,
    string Name,
    [property: Description("5x5, 6x6, 7x7, 8x8 or 11x11")] string Format,
    bool IsActive,
    bool HasPrices,
    bool HasHoursWithoutPrice);

internal sealed record OutsideBooking(
    Guid BookingId, Guid FieldId, [property: Description("Held, Match, Own or Game")] string Kind, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>The body of O-08.</summary>
internal sealed record ComplexSettingsResponse(
    Guid Id,
    int Version,
    string CompanyName,
    [property: Description("Active or Hidden")] string Status,
    DateTimeOffset? HiddenUntil,
    string? HideReason,
    ComplexLook Visible,
    WaitingChangeDto? WaitingChange,
    RejectedChangeDto? Rejection,
    IReadOnlyList<string> Amenities,
    IReadOnlyList<OpenDay> Hours,
    IReadOnlyList<SettingsField> Fields,
    IReadOnlyList<OutsideBooking> OutsideHours,
    int FreeCancellationHours);

/// <summary>Reads the form of O-08.</summary>
internal sealed class SettingsView(FieldsDbContext db, IBookingsQueries bookings, ISettingsQueries settings, TimeProvider clock)
{
    /// <summary>Null for a complex of somebody else, as if it did not exist.</summary>
    public async Task<ComplexSettingsResponse?> LoadAsync(Guid complexId, Guid ownerId, CancellationToken cancellationToken)
    {
        var complex = await db.Complexes.AsNoTracking()
            .Include(c => c.Hours).Include(c => c.Photos).Include(c => c.Fields).ThenInclude(f => f.Prices)
            .AsSplitQuery()
            .SingleOrDefaultAsync(c => c.Id == complexId && c.OwnerId == ownerId, cancellationToken);
        if (complex is null)
        {
            return null;
        }

        var (waiting, rejected) = (await db.ComplexChanges.LatestOfAsync([complexId], cancellationToken)).GetValueOrDefault(complexId);
        var hidden = complex.IsHiddenAt(clock.GetUtcNow());
        var zone = TimeZoneInfo.FindSystemTimeZoneById(complex.TimeZone);
        var coming = await bookings.GetComingAsync([.. complex.Fields.Select(f => f.Id)], cancellationToken);

        return new ComplexSettingsResponse(
            complex.Id,
            complex.SettingsVersion,
            complex.CompanyName,
            hidden ? "Hidden" : "Active",
            hidden ? complex.HiddenUntil : null,
            hidden ? complex.HideReason : null,
            complex.Look(),
            waiting is null ? null : new WaitingChangeDto(
                waiting.Id, waiting.SentAt, Names(waiting.Changed), waiting.New.Name, waiting.New.Address, waiting.New.District,
                waiting.New.Latitude, waiting.New.Longitude, waiting.New.PhotoIds),
            rejected is null ? null : new RejectedChangeDto(
                rejected.Id, rejected.SentAt, Names(rejected.Changed), rejected.New.Name, rejected.New.Address, rejected.New.District,
                rejected.New.Latitude, rejected.New.Longitude, rejected.New.PhotoIds, rejected.Reason!, rejected.ClosedAt!.Value),
            complex.Amenities,
            OpenDay.Of(complex.Hours),
            [
                .. complex.Fields.OrderBy(f => f.Position).Select(f => new SettingsField(
                    f.Id, f.Name, f.Format, f.IsActive, PriceGrid.InHours(complex.Hours, f.Prices).Count > 0,
                    PriceGrid.HasHoles(complex.Hours, f.Prices))),
            ],
            [
                .. coming.Where(b => !SlotPricing.Look(zone, complex.Hours, [], b.StartsAt, b.EndsAt).IsOpen)
                    .Select(b => new OutsideBooking(b.BookingId, b.FieldId, b.Kind, b.StartsAt, b.EndsAt)),
            ],
            (await settings.GetCurrentAsync(cancellationToken)).FreeCancellationHours);
    }

    public static IReadOnlyList<string> Names(IEnumerable<LookPart> parts) => [.. parts.Select(p => p.ToString())];
}

internal static class ComplexChanges
{
    /// <summary>By the complex: the change that waits, and the last one when an admin has rejected it. At most one of the two.</summary>
    public static async Task<IReadOnlyDictionary<Guid, (ComplexChange? Waiting, ComplexChange? Rejected)>> LatestOfAsync(
        this IQueryable<ComplexChange> changes, IReadOnlyCollection<Guid> complexIds, CancellationToken cancellationToken)
    {
        // A change that the owner has withdrawn does not bring an older rejection back.
        var latest = await changes.AsNoTracking()
            .Where(c => complexIds.Contains(c.ComplexId)
                && c.Number == changes.Where(other => other.ComplexId == c.ComplexId).Max(other => other.Number))
            .ToListAsync(cancellationToken);
        return latest.ToDictionary(
            c => c.ComplexId, c => (c.Status == ChangeStatus.Waiting ? c : null, c.Status == ChangeStatus.Rejected ? c : null));
    }
}
