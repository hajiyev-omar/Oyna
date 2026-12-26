using Access.Data;
using Access.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>
/// POST /scanner/check-ins/{id}/confirm, /reject and /readmit (S-02, S-03): what staff decided after comparing the face.
/// </summary>
internal static class DecideCheckIn
{
    internal enum Decision
    {
        Confirm,
        Reject,
        Readmit,
    }

    internal sealed record Command(Guid UserId, Guid CheckInId, Decision Decision) : ICommand<EntryDto>;

    internal sealed class Handler(AccessDbContext db, StaffGate staff, Gate gate, TimeProvider clock)
        : ICommandHandler<Command, EntryDto>
    {
        public async Task<Result<EntryDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            var scanned = await db.CheckIns.AsNoTracking()
                .Where(c => c.Id == command.CheckInId)
                .Select(c => new { c.ComplexId, c.PlayerId })
                .SingleOrDefaultAsync(cancellationToken);
            if (scanned is null)
            {
                return AccessErrors.CheckInNotFound;
            }

            var member = await staff.RequireAsync(command.UserId, scanned.ComplexId, cancellationToken);
            if (member.IsFailure)
            {
                return member.Error;
            }

            if (scanned.PlayerId == command.UserId && command.Decision != Decision.Reject)
            {
                return AccessErrors.OwnEntry;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockPlayerAsync(scanned.PlayerId, cancellationToken);
            var checkIn = await db.CheckIns.SingleAsync(c => c.Id == command.CheckInId, cancellationToken);   // after the lock
            var now = clock.GetUtcNow();
            var result = command.Decision == Decision.Reject
                ? Reject(checkIn, member.Value.Id, now)
                : await LetInAsync(checkIn, member.Value.Id, isAgain: command.Decision == Decision.Readmit, now, cancellationToken);

            // Also after a refusal: the scan of a player who is in by now becomes the one that can let them in again.
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        private static Result<EntryDto> Reject(CheckIn checkIn, Guid staffId, DateTimeOffset now)
        {
            if (checkIn.Status == CheckInStatus.Confirmed)
            {
                return AccessErrors.AlreadyDecided;
            }

            if (checkIn.Status == CheckInStatus.Scanned)
            {
                checkIn.Reject(staffId, now);
            }

            return new EntryDto(checkIn.Id, checkIn.DecidedAt!.Value);
        }

        private async Task<Result<EntryDto>> LetInAsync(
            CheckIn checkIn, Guid staffId, bool isAgain, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (checkIn.Status == CheckInStatus.Confirmed)
            {
                return new EntryDto(checkIn.Id, checkIn.DecidedAt!.Value);
            }

            if (checkIn.Status == CheckInStatus.Rejected)
            {
                return AccessErrors.AlreadyDecided;
            }

            if (checkIn.IsExpiredAt(now))
            {
                return AccessErrors.ScanExpired;
            }

            var seat = await gate.RequireSeatAsync(checkIn.MatchId, checkIn.PlayerId, cancellationToken);
            if (seat.IsFailure)
            {
                return await gate.AboutAsync(seat.Error, checkIn.PlayerId, cancellationToken);
            }

            if (now >= seat.Value.EndsAt)
            {
                return await gate.AboutAsync(AccessErrors.MatchOver, checkIn.PlayerId, cancellationToken);
            }

            var entry = await gate.EntryOfAsync(checkIn.BookingId, checkIn.PlayerId, cancellationToken);
            checkIn.IsRepeat = entry is not null;
            if (entry is not null && !isAgain)
            {
                return await gate.UsedAsync(entry, checkIn, seat.Value, cancellationToken);
            }

            if (entry is null && isAgain)
            {
                return AccessErrors.NotEnteredYet;
            }

            checkIn.Confirm(staffId, now);
            return new EntryDto(checkIn.Id, now);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            Map(app, "confirm", Decision.Confirm).Produces<EntryDto>();
            Map(app, "readmit", Decision.Readmit).Produces<EntryDto>();
            Map(app, "reject", Decision.Reject).Produces(StatusCodes.Status204NoContent);
        }

        private static RouteHandlerBuilder Map(IEndpointRouteBuilder app, string route, Decision decision) =>
            app.MapPost($"{ScannerRoutes.CheckIns}/{{id:guid}}/{route}", async (
                    Guid id, IUserContext user, ICommandHandler<Command, EntryDto> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, decision), cancellationToken);
                    return result.Match(
                        entry => decision == Decision.Reject ? Results.NoContent() : Results.Ok(entry), CustomResults.Problem);
                })
                .ForScanner()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
