using System.ComponentModel;
using Access.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Identity.Contracts;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>GET /owner/bookings/{id} (O-05): the match with its players and their entry, or the customer of an own booking.</summary>
internal static class GetOwnerBooking
{
    internal sealed record Query(Caller Caller, Guid Id) : IQuery<Response>;

    internal sealed record Response(
        Guid Id,
        long Number,
        [property: Description("Match, Own or Game")] string Kind,
        [property: Description("Held, Confirmed, Completed, Expired or Cancelled")] string Status,
        Guid ComplexId,
        string ComplexName,
        FieldDto Field,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        long PriceMinor,
        DateTimeOffset? HoldExpiresAt,
        bool CanCancel,
        CancelledPart? Cancelled,
        MatchPart? Match,
        OwnPart? Own,
        GameDto? Game,
        DateTimeOffset ServerTime);

    internal sealed record CancelledPart(
        [property: Description("ByCaptain, NotGathered, ByOwner or ByAdmin")] string CancelledBy, DateTimeOffset At, string? Note);

    internal sealed record MatchPart(
        Guid Id, Captain Captain, int TakenSeats, int Capacity, GatheringPart Gathering, DateTimeOffset EntryOpensAt,
        IReadOnlyList<Player> Players);

    /// <param name="Phone">Masked by Identity; the whole number never comes here.</param>
    internal sealed record Captain(string Name, string? Phone, int? Rating, bool IsNew);

    internal sealed record GatheringPart(DateTimeOffset Deadline, bool IsOver);

    internal sealed record Player(Guid Id, string Name, bool IsCaptain, EntryPart? Entry, bool IsNoShow);

    internal sealed record EntryPart(DateTimeOffset At, [property: Description("Qr or Manual")] string Method);

    internal sealed record OwnPart(Guid SeriesId, string CustomerName, string? CustomerPhone, string? Note, int Later);

    internal sealed class Handler(
        BookingsDbContext db,
        OwnerGate gate,
        OccupiedTime occupied,
        IMatchesQueries matches,
        IPlayersQueries players,
        IAccessQueries access,
        IIdentityQueries identity,
        TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var found = await gate.BookingAsync(query.Caller, query.Id, Right.Everyday, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            var (place, booking) = found.Value;
            var now = clock.GetUtcNow();
            var match = booking.Kind == BookingKind.Match
                ? (await matches.GetOfBookingsAsync([booking.Id], cancellationToken)).GetValueOrDefault(booking.Id)
                : null;
            var status = CancellationRules.StatusOf(booking, match, now);
            var canCancel = (place.IsOwner || booking.Kind == BookingKind.Own)
                && CancellationRules.Check(booking, match, now) is null;
            return new Response(
                booking.Id,
                booking.Number,
                booking.Kind == BookingKind.Championship ? "Game" : booking.Kind.ToString(),
                status.ToString(),
                place.Complex.Id,
                place.Complex.Name,
                FieldDto.Of(place.Field(booking.FieldId)),
                booking.StartsAt,
                booking.EndsAt,
                booking.PriceMinor,
                status == BookingStatus.Held ? booking.HoldExpiresAt : null,
                canCancel,
                status == BookingStatus.Cancelled ? await CancelledAsync(booking, match, cancellationToken) : null,
                match is null ? null : await MatchAsync(match, now, cancellationToken),
                booking.Kind == BookingKind.Own ? await OwnAsync(booking, cancellationToken) : null,
                GameDto.Of((await occupied.GamesAsync([booking], cancellationToken)).GetValueOrDefault(booking.Id)),
                now);
        }

        private async Task<CancelledPart> CancelledAsync(Booking booking, BookedMatch? match, CancellationToken cancellationToken)
        {
            if (booking.CancelReason is not { } reason)
            {
                return new CancelledPart(match!.CancelReason!, match.CancelledAt ?? booking.UpdatedAt, Note: null);
            }

            var note = await db.Actions.AsNoTracking()
                .Where(a => a.BookingId == booking.Id && a.Action == OwnerActionType.BookingCancelled)
                .Select(a => a.Reason)
                .FirstOrDefaultAsync(cancellationToken);
            return new CancelledPart(reason.ToString(), booking.UpdatedAt, note);
        }

        private async Task<MatchPart> MatchAsync(BookedMatch match, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var summaries = await players.GetSummariesAsync([.. match.Players, match.CaptainId], cancellationToken);
            var attendance = (await access.GetAttendanceAsync([match.MatchId], cancellationToken))[match.MatchId];
            var entries = attendance.Entries.ToDictionary(e => e.PlayerId);
            var captain = summaries[match.CaptainId];
            return new MatchPart(
                match.MatchId,
                new Captain(
                    captain.Name, await identity.GetMaskedPhoneAsync(match.CaptainId, cancellationToken), captain.Rating, captain.IsNew),
                match.Players.Count,
                match.Capacity,
                new GatheringPart(match.GatherDeadline, now >= match.GatherDeadline),
                match.EntryOpensAt,
                [
                    .. match.Players.Select(id => new Player(
                        id,
                        summaries[id].Name,
                        id == match.CaptainId,
                        entries.TryGetValue(id, out var entry) ? new EntryPart(entry.EnteredAt, entry.Method) : null,
                        attendance.NoShows.Contains(id))),
                ]);
        }

        private async Task<OwnPart> OwnAsync(Booking booking, CancellationToken cancellationToken)
        {
            var own = await db.OwnBookings.AsNoTracking().SingleAsync(o => o.BookingId == booking.Id, cancellationToken);
            var later = await db.OwnBookings.LaterThan(db, own.SeriesId, booking).CountAsync(cancellationToken);
            return new OwnPart(own.SeriesId, own.CustomerName, own.CustomerPhone, own.Note, later);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{OwnerRoutes.Bookings}/{{id:guid}}", async (
                    Guid id, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.ToCaller(), id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Response>();
    }
}
