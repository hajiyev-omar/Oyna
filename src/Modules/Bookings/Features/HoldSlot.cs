using System.Text.Json;
using System.Text.Json.Serialization;
using Bookings.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using FluentValidation;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Features;

/// <summary>T1 of the core document: a player holds a slot for <c>hold_minutes</c> while filling in the match.</summary>
internal static class HoldSlot
{
    internal sealed record Request(Guid RequestId, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    internal sealed record Response(
        Guid BookingId,
        string Status,
        Guid FieldId,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        long PriceMinor,
        DateTimeOffset HoldExpiresAt,
        DateTimeOffset ServerTime)
    {
        /// <summary>True when the response is a stored one (HTTP 200 instead of 201). Not part of the stored body.</summary>
        [JsonIgnore]
        public bool Replayed { get; init; }

        public static Response Of(Booking booking, DateTimeOffset now) => new(
            booking.Id,
            booking.Status.ToString(),
            booking.FieldId,
            booking.StartsAt,
            booking.EndsAt,
            booking.PriceMinor,
            booking.HoldExpiresAt!.Value,
            now);
    }

    internal sealed record Command(Guid UserId, Guid RequestId, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
        : ICommand<Response>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.FieldId).NotEmpty();
            RuleFor(c => c.StartsAt).NotEqual(default(DateTimeOffset));
            RuleFor(c => c.EndsAt).GreaterThan(c => c.StartsAt).WithMessage("The period must end after it starts.");
        }
    }

    internal sealed class Handler(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        HoldExpiry expiry,
        IFieldsQueries fields,
        IMatchesQueries matches,
        ISettingsQueries settings,
        TimeProvider clock) : ICommandHandler<Command, Response>
    {
        private const string OverlapConstraint = "ex_bookings_no_overlap";
        private const string OneHoldConstraint = "ux_bookings_one_hold_per_player";

        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var hash = HoldRequestHash.Compute(command.FieldId, command.StartsAt, command.EndsAt);

            // 1. Light read: a retry of an old successful request gets its stored answer (rule 6),
            //    even when time-dependent guards below would now say no.
            if (await FindStoredAsync(command, hash, clock.GetUtcNow(), cancellationToken) is { } stored)
            {
                return stored;
            }

            // 2. Platform settings: read once, before the transaction. The booking keeps what it needs from them.
            var platform = await settings.GetCurrentAsync(cancellationToken);

            // Lead time: before any lock or insert.
            if (Booking.CheckLeadTime(command.StartsAt, clock.GetUtcNow(), platform) is { } tooLate)
            {
                return tooLate;
            }

            // 3. Price and rules of the field come from its owner module, never from a copy. A refusal here costs no lock.
            var quote = await QuoteAsync(command, cancellationToken);
            return quote.IsFailure ? quote.Error : await HoldInTransactionAsync(command, hash, platform, cancellationToken);   // 4-9
        }

        private async Task<Result<FieldSlotQuote>> QuoteAsync(Command command, CancellationToken cancellationToken)
        {
            var quote = await fields.GetSlotQuoteAsync(command.FieldId, command.StartsAt, command.EndsAt, cancellationToken);
            return quote.Status switch
            {
                SlotQuoteStatus.Available => quote,
                SlotQuoteStatus.FieldNotFound => BookingErrors.FieldNotFound,
                SlotQuoteStatus.OutsideOpeningHours => BookingErrors.OutsideOpeningHours,
                SlotQuoteStatus.TooFarAhead => BookingErrors.TooFarAhead,
                _ => BookingErrors.InvalidPeriod,
            };
        }

        private async Task<Result<Response>> HoldInTransactionAsync(
            Command command, byte[] hash, PlatformSettings platform, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // 4. One player at a time: serialises the player's own holds and the limit count below.
            await db.Database.LockPlayerAsync(command.UserId, cancellationToken);

            var now = clock.GetUtcNow();

            // 5. A parallel retry with the same RequestId has finished while we waited for the lock.
            if (await FindStoredAsync(command, hash, now, cancellationToken) is { } storedUnderLock)
            {
                return storedUnderLock;
            }

            // 5b. One insert per field at a time. Two overlapping inserts that run together each find the other's
            //     uncommitted row inside the exclusion-constraint check and wait for each other: PostgreSQL resolves
            //     that as a deadlock, one victim per second, which a client would see as a 500. Queued here, the
            //     loser instead meets the committed booking and gets a plain SlotTaken. Taken after the player's lock,
            //     in the same order by everyone, so the two locks cannot form a cycle.
            await db.Database.LockFieldAsync(command.FieldId, cancellationToken);

            // 5c. Asked again: the owner changes hours, prices and the switch of a field under the same lock.
            var quoted = await QuoteAsync(command, cancellationToken);
            if (quoted.IsFailure)
            {
                return quoted.Error;
            }

            var quote = quoted.Value;

            // 6. Expired holds of this field and of this player step aside (conditional UPDATE, 0 rows = nothing to do).
            //    Each one publishes BookingExpiredV1 into this transaction's outbox: an early return below rolls back
            //    both the expiry and its events, and the timer expires those bookings later.
            await expiry.ExpireOverdueAsync(command.FieldId, command.UserId, now, cancellationToken);

            // 6b. Time that the owner has closed looks like a taken slot. A closing is saved under the lock of the field.
            if (await db.Closings.ActiveIn([command.FieldId], new Span(command.StartsAt, command.EndsAt)).AnyAsync(cancellationToken))
            {
                return BookingErrors.SlotTaken;
            }

            // 7. Limits. The Held check is more specific than the total, so it goes first.
            if (await CheckLimitsAsync(command, platform, cancellationToken) is { } refused)
            {
                return refused;
            }

            // 8. Domain rules and the insert.
            var created = Booking.Hold(Guid.NewGuid(), command.FieldId, quote.OwnerId, command.UserId,
                command.StartsAt, command.EndsAt, quote.PriceMinor, now, platform);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var booking = created.Value;
            var response = Response.Of(booking, now);
            db.Bookings.Add(booking);
            db.Requests.Add(IdempotentRequest.Create(
                command.UserId, command.RequestId, hash, 201, JsonSerializer.Serialize(response), now));

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation(OverlapConstraint))
            {
                return BookingErrors.SlotTaken;
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(OneHoldConstraint))
            {
                return BookingErrors.HoldAlreadyActive;
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                // Cannot happen under the player's advisory lock; kept as the last line of defence.
                db.ChangeTracker.Clear();
                return await FindStoredAsync(command, hash, clock.GetUtcNow(), cancellationToken) ?? BookingErrors.SlotTaken;
            }

            // 9. Event and timer in the same transaction as the row (rule 3, rule 8). Sent only after the commit.
            await outbox.PublishAsync(ToSlotHeld(booking, now));
            await outbox.ScheduleAsync(
                new BookingsModule.HoldExpired(booking.Id), booking.HoldExpiresAt!.Value + Booking.TimerDelay);

            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return response;
        }

        private async Task<Error?> CheckLimitsAsync(
            Command command, PlatformSettings platform, CancellationToken cancellationToken)
        {
            var held = await db.Bookings
                .Where(b => b.HeldBy == command.UserId && b.Status == BookingStatus.Held)
                .Select(b => (Guid?)b.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (held is { } bookingId)
            {
                // With a match it is only waiting for MatchCreatedV1 or MatchCancelledV1.
                return (await matches.FindBookingsWithMatchAsync([bookingId], cancellationToken)).Count > 0
                    ? BookingErrors.NotReady
                    : BookingErrors.HoldAlreadyActive;
            }

            // By seats, not by held_by: the captaincy can be handed over, and joining counts too.
            var active = await matches.GetActiveMatchesAsync(command.UserId, cancellationToken);
            return active.Count >= platform.ActiveMatchLimit ? BookingErrors.TooManyActiveBookings
                : active.Any(m => m.StartsAt < command.EndsAt && command.StartsAt < m.EndsAt) ? BookingErrors.TimeOverlap
                : null;
        }

        private async Task<Result<Response>?> FindStoredAsync(
            Command command, byte[] hash, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var stored = await db.Requests
                .AsNoTracking()
                .Where(r => r.UserId == command.UserId && r.RequestId == command.RequestId)
                .Select(r => new { r.PayloadHash, r.Response })
                .SingleOrDefaultAsync(cancellationToken);

            if (stored is null)
            {
                return null;
            }

            if (!stored.PayloadHash.AsSpan().SequenceEqual(hash))
            {
                return BookingErrors.RequestPayloadMismatch;
            }

            // The stored body is replayed, but the clock is fresh: clients count down from serverTime.
            var original = JsonSerializer.Deserialize<Response>(stored.Response!)!;
            return original with { ServerTime = now, Replayed = true };
        }

        private static SlotHeldV1 ToSlotHeld(Booking booking, DateTimeOffset now) => new(
            Guid.NewGuid(),
            now,
            booking.Version,
            booking.Id,
            booking.FieldId,
            booking.OwnerId,
            booking.HeldBy!.Value,
            booking.StartsAt,
            booking.EndsAt,
            booking.PriceMinor,
            booking.HoldExpiresAt!.Value);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("bookings/holds", async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, request.RequestId, request.FieldId, request.StartsAt, request.EndsAt);

                    var result = await handler.Handle(command, cancellationToken);

                    // 201 for a new hold, 200 for a replay of the same request.
                    return result.Match(
                        response => response.Replayed
                            ? Results.Ok(response)
                            : Results.Created($"/api/v1/{GetCurrentHold.Route}", response),
                        CustomResults.Problem);
                })
                .WithTags("Bookings")
                .RequireAuthorization(Policies.Player)
                .RequireRateLimiting(RateLimitPolicies.SlotHolds)
                .Produces<Response>(StatusCodes.Status201Created)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
