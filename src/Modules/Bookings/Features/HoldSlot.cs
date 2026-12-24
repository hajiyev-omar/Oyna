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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Settings.Contracts;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Features;

/// <summary>T1 of the core document: a player holds a slot for <c>hold_minutes</c> while the group pays.</summary>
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
        DateTimeOffset CollectionDeadline,
        DateTimeOffset FreeCancelUntil,
        DateTimeOffset ServerTime)
    {
        /// <summary>True when the response is a stored one (HTTP 200 instead of 201). Not part of the stored body.</summary>
        [JsonIgnore]
        public bool Replayed { get; init; }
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
        ISettingsQueries settings,
        TimeProvider clock,
        IOptions<BookingsOptions> options) : ICommandHandler<Command, Response>
    {
        private const string OverlapConstraint = "ex_bookings_no_overlap";
        private const string OneHoldConstraint = "ux_bookings_one_hold_per_player";
        private const string RequestKeyConstraint = "pk_requests";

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

            // Lead time: before any lock or insert, so ck_deadline_before_start never reaches a user.
            if (Booking.CheckLeadTime(command.StartsAt, clock.GetUtcNow(), platform) is { } tooLate)
            {
                return tooLate;
            }

            // 3. Price and rules of the field come from its owner module, never from a copy.
            var quote = await fields.GetSlotQuoteAsync(command.FieldId, command.StartsAt, command.EndsAt, cancellationToken);
            if (quote.Status != SlotQuoteStatus.Available)
            {
                return quote.Status switch
                {
                    SlotQuoteStatus.FieldNotFound => BookingErrors.FieldNotFound,
                    SlotQuoteStatus.OutsideOpeningHours => BookingErrors.OutsideOpeningHours,
                    _ => BookingErrors.InvalidPeriod,
                };
            }

            // 4-9. The transaction.
            return await HoldInTransactionAsync(command, hash, quote, platform, cancellationToken);
        }

        private async Task<Result<Response>> HoldInTransactionAsync(
            Command command, byte[] hash, FieldSlotQuote quote, PlatformSettings platform, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // 4. One player at a time: serialises the player's own holds and the limit count below.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext({command.UserId.ToString()}))", cancellationToken);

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
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext({"field:" + command.FieldId}))", cancellationToken);

            // 6. Expired holds of this field and of this player step aside (conditional UPDATE, 0 rows = nothing to do).
            //    Each one publishes BookingExpiredV1 into this transaction's outbox: an early return below rolls back
            //    both the expiry and its events, and the timer expires those bookings later.
            await expiry.ExpireOverdueAsync(command.FieldId, command.UserId, now, cancellationToken);

            // 7. Limits. The Held check is more specific than the total, so it goes first.
            if (await db.Bookings.AnyAsync(b => b.HeldBy == command.UserId && b.Status == BookingStatus.Held, cancellationToken))
            {
                return BookingErrors.HoldAlreadyActive;
            }

            // A confirmed booking counts until its period ends, even if the BookingEnded timer is late.
            var utcNow = now.UtcDateTime;
            var active = await db.Bookings.CountAsync(
                b => b.HeldBy == command.UserId
                     && (b.Status == BookingStatus.Held
                         || b.Status == BookingStatus.Collecting
                         || (b.Status == BookingStatus.Confirmed && b.Period.UpperBound > utcNow)),
                cancellationToken);
            if (active >= platform.ActiveMatchLimit)
            {
                return BookingErrors.TooManyActiveBookings;
            }

            // 8. Domain rules and the insert.
            var created = Booking.Hold(Guid.NewGuid(), command.FieldId, quote.OwnerId, command.UserId,
                command.StartsAt, command.EndsAt, quote.PriceMinor, now, platform, options.Value);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var booking = created.Value;
            var response = ToResponse(booking, now);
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
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(RequestKeyConstraint))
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

        private static Response ToResponse(Booking booking, DateTimeOffset now) => new(
            booking.Id,
            booking.Status.ToString(),
            booking.FieldId,
            booking.StartsAt,
            booking.EndsAt,
            booking.PriceMinor,
            booking.HoldExpiresAt!.Value,
            booking.CollectionDeadline!.Value,
            booking.FreeCancelUntil!.Value,
            now);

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
            booking.CommissionBps,
            booking.HoldExpiresAt!.Value,
            booking.CollectionDeadline!.Value,
            booking.FreeCancelUntil!.Value);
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

                    // 201 for a new hold, 200 for a replay of the same request. No Location: there is no GET yet.
                    return result.Match(
                        response => response.Replayed
                            ? Results.Ok(response)
                            : Results.Json(response, statusCode: StatusCodes.Status201Created),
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
