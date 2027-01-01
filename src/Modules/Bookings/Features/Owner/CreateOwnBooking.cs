using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bookings.Data;
using Bookings.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Features.Owner;

/// <summary>
/// POST /owner/own-bookings (O-04b, T14): one date or a repeat of up to 8 weeks for a customer by phone or at the desk. The dates that are
/// not free come back from the form as <c>skip</c>: nothing is left out that the owner has not seen.
/// </summary>
internal static partial class CreateOwnBooking
{
    internal sealed record Request(
        Guid RequestId,
        Guid FieldId,
        DateTimeOffset StartsAt,
        int Minutes,
        string? CustomerName,
        long? PriceMinor,
        int Weeks = 1,
        string? CustomerPhone = null,
        string? Note = null,
        IReadOnlyList<DateTimeOffset>? Skip = null);

    /// <summary>Never logged and never stored as it is: it has the data of the customer.</summary>
    internal sealed record Command(
        Caller Caller, Guid RequestId, OwnSlots Slots, string CustomerName, string? CustomerPhone, long? PriceMinor, string? Note,
        IReadOnlyList<DateTimeOffset> Skip) : ICommand<Response>;

    internal sealed record Response(bool Created, Series Series);

    /// <summary>The body, also in <c>bookings.requests</c>: without the customer.</summary>
    internal sealed record Series(Guid SeriesId, IReadOnlyList<Item> Bookings);

    internal sealed record Item(Guid Id, long Number, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    internal sealed class Validator : AbstractValidator<Command>
    {
        private const long MaxPrice = 10_000_000;

        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.CustomerName).Length(2, 60).Must(HasNoZero);
            RuleFor(c => c.CustomerPhone).Must(p => p is null || PhoneNumber().IsMatch(p))
                .WithMessage("The phone must be +994 followed by 9 digits.");
            RuleFor(c => c.PriceMinor).NotNull().InclusiveBetween(0, MaxPrice);
            RuleFor(c => c.Note).MaximumLength(500).Must(HasNoZero);
            RuleFor(c => c.Skip).Must(s => s.Count < OwnBooking.MaxWeeks).WithMessage("The first date cannot be left out.");
        }

        /// <summary>PostgreSQL cannot store it.</summary>
        private static bool HasNoZero(string? text) => text?.Contains('\0') != true;
    }

    internal sealed class Handler(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        OwnerGate gate,
        OwnDates dates,
        HoldExpiry expiry,
        TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var found = await gate.FieldAsync(command.Caller, command.Slots.FieldId, Right.Everyday, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            var hash = HashOf(command);
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockFieldAsync(command.Slots.FieldId, cancellationToken);
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeatedMeanwhile)
            {
                return repeatedMeanwhile;
            }

            var now = clock.GetUtcNow();
            if (command.Slots.Check(now) is { } invalid)
            {
                return invalid;
            }

            await expiry.ExpireOverdueAsync(command.Slots.FieldId, now, cancellationToken);
            var free = await dates.ReadAsync(command.Slots, now, cancellationToken);
            if (CheckDates(free.Dates, command.Skip) is { } refused)
            {
                return refused;
            }

            var (place, seriesId) = (found.Value, Guid.NewGuid());
            var bookings = free.Dates.Where(d => d.Problem is null)
                .Select(d => Booking.ForOwner(
                    Guid.NewGuid(), command.Slots.FieldId, free.OwnerId, d.StartsAt, d.EndsAt, command.PriceMinor!.Value, now))
                .ToList();
            foreach (var booking in bookings)
            {
                db.Bookings.Add(booking);
                db.OwnBookings.Add(new OwnBooking
                {
                    BookingId = booking.Id,
                    SeriesId = seriesId,
                    CustomerName = command.CustomerName,
                    CustomerPhone = command.CustomerPhone,
                    Note = command.Note,
                });
                db.Actions.Add(OwnerAction.Of(OwnerActionType.OwnBookingCreated, place.Actor, now, booking.Id));
                await outbox.ScheduleAsync(new BookingsModule.BookingEnded(booking.Id), booking.EndsAt + Booking.TimerDelay);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);   // the numbers come from the database
                var series = new Series(
                    seriesId, [.. bookings.Select(b => new Item(b.Id, b.Number, b.StartsAt, b.EndsAt))]);
                db.Requests.Store(command.Caller.UserId, command.RequestId, hash, StatusCodes.Status201Created, series, now);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                await outbox.FlushOutgoingMessagesAsync();
                return new Response(Created: true, series);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                return BookingErrors.RequestPayloadMismatch;   // at the same moment, for another field
            }
        }

        /// <summary>The first date has to be free, and the others are left out only if the form has shown them.</summary>
        private static Error? CheckDates(IReadOnlyList<OwnDate> all, IReadOnlyList<DateTimeOffset> skip) => all[0].Problem switch
        {
            OwnDates.OutsideOpeningHours => BookingErrors.OutsideOpeningHours,
            not null => BookingErrors.SlotTaken,
            _ => all.Where(d => d.Problem is not null).Select(d => d.StartsAt).ToHashSet().SetEquals(skip)
                ? null
                : BookingErrors.DatesChanged(all),
        };

        private async Task<Result<Response>?> ReplayAsync(Command command, byte[] hash, CancellationToken cancellationToken)
        {
            var stored = await db.Requests.FindStoredAsync<Series>(
                command.Caller.UserId, command.RequestId, hash, BookingErrors.RequestPayloadMismatch, cancellationToken);
            return stored is null ? null : stored.IsFailure ? stored.Error : new Response(Created: false, stored.Value);
        }

        private static byte[] HashOf(Command command) => SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            Call = "own-booking",
            command.Slots.FieldId,
            command.Slots.StartsAt.UtcTicks,
            command.Slots.Minutes,
            command.Slots.Weeks,
            command.CustomerName,
            command.CustomerPhone,
            command.PriceMinor,
            command.Note,
            Skip = command.Skip.Select(s => s.UtcTicks).Order(),
        })));
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(OwnerRoutes.OwnBookings, async (
                    Request request, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.ToCaller(),
                        request.RequestId,
                        new OwnSlots(request.FieldId, request.StartsAt, request.Minutes, request.Weeks),
                        NameText.Clean(request.CustomerName ?? string.Empty),
                        OrNull(request.CustomerPhone),
                        request.PriceMinor,
                        OrNull(request.Note),
                        request.Skip ?? []);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created
                            ? Results.Created($"/api/v1/{OwnerRoutes.Bookings}/{r.Series.Bookings[0].Id}", r.Series)
                            : Results.Ok(r.Series),
                        CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Series>(StatusCodes.Status201Created)
                .Produces<Series>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);

        private static string? OrNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    [GeneratedRegex(@"^\+994[0-9]{9}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneNumber();
}
