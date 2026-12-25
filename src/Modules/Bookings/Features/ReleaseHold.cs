using Bookings.Data;
using Bookings.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Features;

/// <summary>T11, DELETE /bookings/holds/{id}: the player goes back from M-15 and the slot is free at once.</summary>
internal static class ReleaseHold
{
    internal sealed record Command(Guid UserId, Guid BookingId) : ICommand;

    internal sealed class Handler(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        BookingTransitions transitions,
        IMatchesQueries matches,
        TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockPlayerAsync(command.UserId, cancellationToken);   // CreateMatch takes it too

            var status = await db.Bookings
                .Where(b => b.Id == command.BookingId && b.HeldBy == command.UserId)
                .Select(b => (BookingStatus?)b.Status)
                .SingleOrDefaultAsync(cancellationToken);
            if (status is null)
            {
                return BookingErrors.HoldNotFound;
            }

            if (status is BookingStatus.Expired or BookingStatus.Cancelled)
            {
                return Result.Success();
            }

            if ((await matches.FindBookingsWithMatchAsync([command.BookingId], cancellationToken)).Count > 0)
            {
                return BookingErrors.HasMatch;
            }

            await transitions.CancelAsync(command.BookingId, CancelReason.ByCaptain, clock.GetUtcNow(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete("bookings/holds/{id:guid}", async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .WithTags("Bookings")
                .RequireAuthorization(Policies.Player)
                .Produces(StatusCodes.Status204NoContent)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
