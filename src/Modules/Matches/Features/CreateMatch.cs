using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Bookings.Contracts;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using FluentValidation;
using Matches.Contracts;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Players.Contracts;
using Settings.Contracts;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Matches.Features;

/// <summary>POST /matches (M-15): the match with the caller as captain in place 1. The event confirms the booking (T2).</summary>
internal static class CreateMatch
{
    internal sealed record Request(
        [property: Description("New for every form, the same for a repeat")] Guid RequestId,
        [property: Description("From the hold")] Guid BookingId,
        [property: AllowedValues("Closed", "Open", "OpenByRequest")] string Access,
        [property: Description("Both ends or none; none for a closed match")] int? RatingMin,
        int? RatingMax,
        [property: Description("Goalkeeper, Defender, Midfielder or Forward; null for any")] string? NeededPosition);

    internal sealed record Command(
        Guid UserId, Guid RequestId, Guid BookingId, string Access, int? RatingMin, int? RatingMax, string? NeededPosition)
        : ICommand<Response>, IConditionsForm;

    internal sealed record Response(bool Created, MatchView Match);

    internal sealed record Stored(Guid MatchId);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            Include(new ConditionsRules());
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.BookingId).NotEmpty();
        }
    }

    internal sealed class Handler(
        MatchesDbContext db,
        IDbContextOutbox<MatchesDbContext> outbox,
        IBookingsQueries bookings,
        IFieldsQueries fields,
        IPlayersQueries players,
        ISettingsQueries settings,
        TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var conditions = ((IConditionsForm)command).ToConditions();
            var hash = conditions.Hash(command.BookingId);
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            if (await players.FindAsync(command.UserId, cancellationToken) is not { } captain)
            {
                return MatchesErrors.ProfileNotFound;
            }

            var hold = await bookings.GetHoldAsync(command.BookingId, cancellationToken);
            if (hold is null || hold.HeldBy != command.UserId)
            {
                return MatchesErrors.HoldNotFound;
            }

            var platform = await settings.GetCurrentAsync(cancellationToken);

            // The locks of HoldSlot and of the HoldExpired timer: nobody expires the hold between the check and the commit,
            // and afterwards they see the match and leave the booking to MatchCreatedV1.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockPlayerAsync(command.UserId, cancellationToken);
            await db.Database.LockFieldAsync(hold.FieldId, cancellationToken);

            if (await ReplayAsync(command, hash, cancellationToken) is { } repeatedMeanwhile)
            {
                return repeatedMeanwhile;
            }

            if (await db.Matches.AnyAsync(m => m.BookingId == command.BookingId, cancellationToken))
            {
                return MatchesErrors.AlreadyCreated;
            }

            var now = clock.GetUtcNow();
            hold = await bookings.GetHoldAsync(command.BookingId, cancellationToken);
            if (hold is not { IsHeld: true } || hold.HoldExpiresAt <= now)
            {
                return MatchesErrors.HoldExpired;
            }

            // Copied under the lock of the field, where FieldDetailsConsumer also writes: a new name cannot pass between the two.
            var card = await fields.GetFieldCardAsync(hold.FieldId, cancellationToken)
                       ?? throw new InvalidOperationException($"Booking {hold.BookingId} has no field.");

            // No limits here: the hold has already been counted as a match of this player.
            var match = Match.Create(
                Guid.NewGuid(), hold.BookingId, command.UserId, hold.StartsAt, hold.EndsAt, hold.PriceMinor,
                ToField(hold.FieldId, card), conditions, InviteCodes.New(), platform, now);
            db.Matches.Add(match);
            db.Seats.Add(new Lobby(match, []).Take(command.UserId, SeatSource.Captain, captain.IsNew, now).Value);
            db.Store(command.UserId, command.RequestId, hash, StatusCodes.Status201Created, new Stored(match.Id), now);
            await outbox.PublishSeatsAsync(match);
            await db.SaveChangesAsync(cancellationToken);

            await outbox.PublishAsync(new MatchCreatedV1(
                Guid.NewGuid(), now, match.Version, match.Id, match.BookingId, match.CaptainId));
            await outbox.ScheduleAsync(new MatchesModule.GatheringEnded(match.Id), match.GatherDeadline + Match.TimerDelay);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();

            return new Response(Created: true, await ViewAsync(match.Id, command.UserId, cancellationToken));
        }

        /// <summary>Null when this request has not created a match.</summary>
        private async Task<Result<Response>?> ReplayAsync(Command command, byte[] hash, CancellationToken cancellationToken)
        {
            var stored = await db.FindStoredAsync<Stored>(command.UserId, command.RequestId, hash, cancellationToken);
            return stored is null ? null
                : stored.IsFailure ? stored.Error
                : new Response(Created: false, await ViewAsync(stored.Value.MatchId, command.UserId, cancellationToken));
        }

        private async Task<MatchView> ViewAsync(Guid matchId, Guid userId, CancellationToken cancellationToken) =>
            (await MatchView.LoadAsync(db, players, matchId, userId, clock.GetUtcNow(), cancellationToken))!;

        private static MatchField ToField(Guid id, FieldCard card) => new(
            id, card.Name, card.ComplexName, card.Address, card.District,
            new Point(card.Longitude, card.Latitude) { SRID = 4326 }, card.Format, card.Indoor);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(MatchRoutes.Matches, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, request.RequestId, request.BookingId, request.Access,
                        request.RatingMin, request.RatingMax, request.NeededPosition);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/{MatchRoutes.Matches}/{r.Match.Id}", r.Match) : Results.Ok(r.Match),
                        CustomResults.Problem);
                })
                .ForMatches()
                .RequireRateLimiting(RateLimitPolicies.MatchRequests)
                .Produces<MatchView>()
                .Produces<MatchView>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
