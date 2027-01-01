using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bookings.Data;
using Bookings.Data.Configurations;
using Bookings.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Features.Owner;

/// <summary>
/// POST /owner/closings (O-06). With <c>Cancel</c> the bookings in the period are cancelled (T10), but only those the form has shown.
/// Championship games and what has started stay in any case.
/// </summary>
internal static class CreateClosing
{
    private const string Cancel = "Cancel";
    private const string Keep = "Keep";

    internal sealed record Request(
        Guid RequestId,
        Guid FieldId,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        [property: Description("Repair, OwnUse or Other; players see it")] string? Reason,
        [property: Description("Cancel or Keep")] string? Bookings,
        string? Comment = null,
        IReadOnlyList<Guid>? CancelBookingIds = null);

    internal sealed record Command(
        Caller Caller, Guid RequestId, ClosingPeriod Period, ClosingReason? Reason, string? Comment, string? Bookings,
        IReadOnlyList<Guid> CancelBookingIds) : ICommand<Response>;

    internal sealed record Response(bool Created, Body Closing);

    /// <param name="Cancelled">How many bookings.</param>
    internal sealed record Body(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt, int Cancelled, int Stayed);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.Reason).NotNull().WithMessage("The reason is Repair, OwnUse or Other.");
            RuleFor(c => c.Comment).MaximumLength(500).Must(c => c?.Contains('\0') != true);
            RuleFor(c => c.Bookings).Must(b => b is Cancel or Keep).WithMessage("Cancel or Keep.");
            RuleFor(c => c.CancelBookingIds).Must(ids => ids.Count <= 1000);
        }
    }

    internal sealed class Handler(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        OwnerGate gate,
        OccupiedTime occupied,
        ClosingPreview preview,
        BookingCancellation cancellation,
        HoldExpiry expiry,
        TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var found = await gate.FieldAsync(command.Caller, command.Period.FieldId, Right.OwnerOnly, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            var hash = HashOf(command);
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            if (command.Period.Check(clock.GetUtcNow()) is { } invalid)
            {
                return invalid;
            }

            var (place, fieldId, time) = (found.Value, command.Period.FieldId, command.Period.Time);
            if (!await preview.HasOpenHoursAsync(place.Complex.Id, time, cancellationToken))
            {
                return BookingErrors.OutsideOpeningHours;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockFieldAsync(fieldId, cancellationToken);
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeatedMeanwhile)
            {
                return repeatedMeanwhile;
            }

            var now = clock.GetUtcNow();
            await expiry.ExpireOverdueAsync(fieldId, now, cancellationToken);
            var live = await occupied.ReadAsync([fieldId], time, now, cancellationToken);
            var toCancel = command.Bookings == Cancel ? live.Where(b => ClosingPreview.CanBeCancelled(b, now)).ToList() : [];
            if (toCancel.Any(b => !command.CancelBookingIds.Contains(b.Booking.Id)))
            {
                return BookingErrors.PeriodChanged(await preview.DescribeAsync(live, now, cancellationToken));
            }

            var closing = Closing.Create(fieldId, time, command.Reason!.Value, command.Comment, command.Caller.UserId, now);
            db.Closings.Add(closing);
            db.Actions.Add(OwnerAction.Of(
                OwnerActionType.TimeClosed, place.Actor, now, closingId: closing.Id, reason: closing.Reason.ToString()));
            var body = new Body(closing.Id, time.From, time.To, toCancel.Count, live.Count - toCancel.Count);
            db.Requests.Store(command.Caller.UserId, command.RequestId, hash, StatusCodes.Status201Created, body, now);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation(ClosingConfiguration.NoOverlap))
            {
                return BookingErrors.AlreadyClosed;
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                return BookingErrors.RequestPayloadMismatch;   // at the same moment, for another field
            }

            foreach (var (booking, match) in toCancel)
            {
                await cancellation.CancelAsync(booking, match, place.Actor, now, cancellationToken, closing: closing);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return new Response(Created: true, body);
        }

        private async Task<Result<Response>?> ReplayAsync(Command command, byte[] hash, CancellationToken cancellationToken)
        {
            var stored = await db.Requests.FindStoredAsync<Body>(
                command.Caller.UserId, command.RequestId, hash, BookingErrors.RequestPayloadMismatch, cancellationToken);
            return stored is null ? null : stored.IsFailure ? stored.Error : new Response(Created: false, stored.Value);
        }

        private static byte[] HashOf(Command command) => SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            Call = "closing",
            command.Period.FieldId,
            From = command.Period.StartsAt.UtcTicks,
            To = command.Period.EndsAt.UtcTicks,
            command.Reason,
            command.Comment,
            command.Bookings,
            Ids = command.CancelBookingIds.Order(),
        })));
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(OwnerRoutes.Closings, async (
                    Request request, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.ToCaller(),
                        request.RequestId,
                        new ClosingPeriod(request.FieldId, request.StartsAt, request.EndsAt),
                        ExactEnum.Parse<ClosingReason>(request.Reason),
                        string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
                        request.Bookings,
                        request.CancelBookingIds ?? []);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/{OwnerRoutes.Closings}/{r.Closing.Id}", r.Closing) : Results.Ok(r.Closing),
                        CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Body>(StatusCodes.Status201Created)
                .Produces<Body>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
