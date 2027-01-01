using Access.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Fields.Contracts;
using Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <param name="IsOwner">Has the role Owner: without it the complexes do not count.</param>
internal sealed record Caller(Guid UserId, bool IsOwner);

/// <summary>A complex where the caller is the owner or a manager.</summary>
internal sealed record Workplace(ComplexCard Complex, Actor Actor)
{
    public bool IsOwner => Actor.Role == ActorRole.Owner;

    public ComplexField Field(Guid fieldId) => Complex.Fields.Single(f => f.Id == fieldId);
}

/// <summary>What the caller may not do here.</summary>
internal enum Right
{
    /// <summary>The owner and the managers.</summary>
    Everyday,

    /// <summary>What players feel: cancelling their bookings and closing time.</summary>
    OwnerOnly,
}

/// <summary>
/// The rights of the owner panel, read on every request. Another complex looks like one that does not exist; a role that is not enough at
/// the own one is <see cref="BookingErrors.OwnerOnly"/>.
/// </summary>
internal sealed class OwnerGate(BookingsDbContext db, IFieldsQueries fields, IAccessQueries staff, IIdentityQueries identity)
{
    /// <summary>By name. Where the caller is both, they are the owner.</summary>
    public async Task<IReadOnlyList<Workplace>> AllAsync(Caller caller, CancellationToken cancellationToken)
    {
        var owned = caller.IsOwner ? await fields.GetComplexesOfOwnerAsync(caller.UserId, cancellationToken) : [];
        var managed = (await PlacesAsync(caller, cancellationToken))
            .Where(p => p.IsManager && owned.All(c => c.Id != p.ComplexId))
            .Select(p => p.ComplexId).ToList();
        var complexes = managed.Count == 0 ? [] : await fields.GetComplexesAsync(managed, cancellationToken);
        return
        [
            .. owned.Select(c => new Workplace(c, new Actor(caller.UserId, ActorRole.Owner)))
                .Concat(complexes.Select(c => new Workplace(c, new Actor(caller.UserId, ActorRole.Manager))))
                .OrderBy(p => p.Complex.Name, StringComparer.Ordinal).ThenBy(p => p.Complex.Id),
        ];
    }

    public async Task<Result<Workplace>> ComplexAsync(
        Caller caller, Guid complexId, Right right, CancellationToken cancellationToken) =>
        await FindAsync(caller, complexId, right, cancellationToken) ?? BookingErrors.ComplexNotFound;

    public async Task<Result<Workplace>> FieldAsync(Caller caller, Guid fieldId, Right right, CancellationToken cancellationToken) =>
        await FindByFieldAsync(caller, fieldId, right, cancellationToken) ?? BookingErrors.FieldNotFound;

    public async Task<Result<(Workplace Place, Booking Booking)>> BookingAsync(
        Caller caller, Guid bookingId, Right right, CancellationToken cancellationToken)
    {
        if (await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookingId, cancellationToken) is not { } booking
            || await FindByFieldAsync(caller, booking.FieldId, right, cancellationToken) is not { } place)
        {
            return BookingErrors.BookingNotFound;
        }

        return place.IsFailure ? place.Error : (place.Value, booking);
    }

    public async Task<Result<(Workplace Place, Closing Closing)>> ClosingAsync(
        Caller caller, Guid closingId, CancellationToken cancellationToken)
    {
        if (await db.Closings.AsNoTracking().SingleOrDefaultAsync(c => c.Id == closingId, cancellationToken) is not { } closing
            || await FindByFieldAsync(caller, closing.FieldId, Right.OwnerOnly, cancellationToken) is not { } place)
        {
            return BookingErrors.ClosingNotFound;
        }

        return place.IsFailure ? place.Error : (place.Value, closing);
    }

    private async Task<Result<Workplace>?> FindByFieldAsync(
        Caller caller, Guid fieldId, Right right, CancellationToken cancellationToken) =>
        await fields.GetFieldCardAsync(fieldId, cancellationToken) is { } card
            ? await FindAsync(caller, card.ComplexId, right, cancellationToken)
            : null;

    /// <summary>Null when the caller has nothing to do with the complex.</summary>
    private async Task<Result<Workplace>?> FindAsync(
        Caller caller, Guid complexId, Right right, CancellationToken cancellationToken)
    {
        if (caller.IsOwner
            && (await fields.GetComplexesOfOwnerAsync(caller.UserId, cancellationToken)).FirstOrDefault(c => c.Id == complexId) is { } own)
        {
            return new Workplace(own, new Actor(caller.UserId, ActorRole.Owner));
        }

        if ((await PlacesAsync(caller, cancellationToken)).FirstOrDefault(p => p.ComplexId == complexId) is not { } place)
        {
            return null;
        }

        return place.IsManager && right == Right.Everyday
            ? new Workplace((await fields.GetComplexesAsync([complexId], cancellationToken)).Single(), new Actor(caller.UserId, ActorRole.Manager))
            : BookingErrors.OwnerOnly;
    }

    private async Task<IReadOnlyList<StaffPlace>> PlacesAsync(Caller caller, CancellationToken cancellationToken) =>
        await staff.GetPlacesOfStaffAsync(
            caller.UserId, await identity.GetPhoneAsync(caller.UserId, cancellationToken), cancellationToken);
}
