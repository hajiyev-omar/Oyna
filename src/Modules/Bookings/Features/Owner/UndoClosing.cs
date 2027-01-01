using Bookings.Data;
using Bookings.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>DELETE /owner/closings/{id}: the hours are for sale again. Bookings that were cancelled do not come back.</summary>
internal static class UndoClosing
{
    internal sealed record Command(Caller Caller, Guid Id) : ICommand;

    internal sealed class Handler(BookingsDbContext db, OwnerGate gate, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var found = await gate.ClosingAsync(command.Caller, command.Id, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockFieldAsync(found.Value.Closing.FieldId, cancellationToken);
            var closing = await db.Closings.SingleAsync(c => c.Id == command.Id, cancellationToken);
            var now = clock.GetUtcNow();
            if (closing.UndoneAt is not null)
            {
                return Result.Success();
            }

            if (closing.Time.To <= now)
            {
                return BookingErrors.ClosingOver;
            }

            closing.Undo(now);
            db.Actions.Add(OwnerAction.Of(OwnerActionType.ClosingUndone, found.Value.Place.Actor, now, closingId: closing.Id));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{OwnerRoutes.Closings}/{{id:guid}}", async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.ToCaller(), id), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
