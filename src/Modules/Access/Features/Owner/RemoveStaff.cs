using Access.Contracts;
using Access.Data;
using Access.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Access.Features.Owner;

/// <summary>DELETE /owner/staff/{id} (O-11): the next request of the scanner is refused, whatever its token says.</summary>
internal static class RemoveStaff
{
    internal sealed record Command(Guid OwnerId, Guid StaffId) : ICommand;

    internal sealed class Handler(
        AccessDbContext db, IDbContextOutbox<AccessDbContext> outbox, IFieldsQueries fields, TimeProvider clock)
        : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var complexes = await fields.GetComplexesOfOwnerAsync(command.OwnerId, cancellationToken);

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var member = (await db.Staff.FromSql($"SELECT * FROM access.staff WHERE id = {command.StaffId} FOR UPDATE")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (member is null || complexes.All(c => c.Id != member.ComplexId))
            {
                return AccessErrors.StaffNotFound;
            }

            if (member.RemovedAt is not null)
            {
                return Result.Success();
            }

            var now = clock.GetUtcNow();
            member.Remove(now);
            db.StaffActions.Add(new StaffAction
            {
                Id = Guid.NewGuid(), StaffId = member.Id, OwnerId = command.OwnerId, Action = StaffActionType.Removed, At = now,
            });
            await outbox.PublishAsync(new StaffChangedV1(
                Guid.NewGuid(), now, member.Version, member.Id, member.Phone, member.UserId, command.OwnerId));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{OwnerRoutes.Staff}/{{id:guid}}", async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForOwners()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
