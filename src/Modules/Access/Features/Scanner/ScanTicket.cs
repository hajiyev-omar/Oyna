using System.Security.Cryptography;
using System.Text;
using Access.Data;
using Access.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>POST /scanner/scans (S-01 to S-03): whose ticket it is. Nobody is in until the entry is confirmed.</summary>
internal static class ScanTicket
{
    internal sealed record Request(Guid RequestId, Guid ComplexId, string? Code);

    internal sealed record Command(Guid UserId, Guid RequestId, Guid ComplexId, string Code) : ICommand<Response>;

    internal sealed record Response(bool IsNew, CheckInDto CheckIn);

    internal sealed record CheckInDto(
        Guid CheckInId,
        DateTimeOffset ScannedAt,
        DateTimeOffset ConfirmUntil,
        PlayerAtGate Player,
        Guid MatchId,
        DateTimeOffset StartsAt,
        string FieldName,
        string? Side,
        DateTimeOffset ServerTime);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.ComplexId).NotEmpty();
            RuleFor(c => c.Code).NotEmpty().MaximumLength(100);
        }
    }

    internal sealed class Handler(AccessDbContext db, StaffGate staff, Gate gate, TicketCodes codes, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var member = await staff.RequireAsync(command.UserId, command.ComplexId, cancellationToken);
            if (member.IsFailure)
            {
                return member.Error;
            }

            // Before the code: it is old when a repeat comes.
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"scan|{command.ComplexId}|{command.Code}"));
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            var now = clock.GetUtcNow();
            var found = await FindTicketAsync(command, now, cancellationToken);
            if (found.IsFailure)
            {
                return found.Error;
            }

            var ticket = found.Value;
            if (ticket.ComplexId != command.ComplexId)
            {
                return AccessErrors.WrongComplex;   // nothing about the player: they are not a guest of this place
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockPlayerAsync(ticket.PlayerId, cancellationToken);
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeatedMeanwhile)
            {
                return repeatedMeanwhile;
            }

            // The ticket was read without the lock, so its place is asked again.
            var seat = ticket.RevokeReason is { } reason
                ? AccessErrors.Revoked(reason)
                : await gate.RequireSeatAsync(ticket.MatchId, ticket.PlayerId, cancellationToken);
            if ((seat.IsFailure ? seat.Error : Gate.CheckTime(ticket.StartsAt, ticket.ValidFrom, ticket.ValidUntil, now)) is { } refused)
            {
                return await gate.AboutAsync(refused, ticket.PlayerId, cancellationToken);
            }

            if (ticket.PlayerId == command.UserId)
            {
                return AccessErrors.OwnEntry;
            }

            var match = seat.Value;
            var entry = await gate.EntryOfAsync(ticket.BookingId, ticket.PlayerId, cancellationToken);
            var checkIn = CheckIn.Scan(ticket, member.Value.Id, isRepeat: entry is not null, now);
            db.CheckIns.Add(checkIn);
            CheckInDto? answer = null;
            if (entry is null)
            {
                answer = new CheckInDto(
                    checkIn.Id, now, now + CheckIn.Lifetime, await gate.PlayerAsync(ticket.PlayerId, cancellationToken), match.MatchId,
                    match.StartsAt, match.FieldName, match.Seats.Single(s => s.PlayerId == ticket.PlayerId).Side, now);
                db.Requests.Store(command.UserId, command.RequestId, hash, StatusCodes.Status201Created, answer, now);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                return AccessErrors.RequestIdReused;   // at the same moment, for another player
            }

            await transaction.CommitAsync(cancellationToken);
            return answer is null
                ? await gate.UsedAsync(entry!, checkIn, match, cancellationToken)
                : new Response(IsNew: true, answer);
        }

        private async Task<Result<Response>?> ReplayAsync(Command command, byte[] hash, CancellationToken cancellationToken)
        {
            var stored = await db.Requests.FindStoredAsync<CheckInDto>(
                command.UserId, command.RequestId, hash, AccessErrors.RequestIdReused, cancellationToken);
            return stored is null ? null
                : stored.IsFailure ? stored.Error
                : new Response(IsNew: false, stored.Value with { ServerTime = clock.GetUtcNow() });
        }

        private async Task<Result<Ticket>> FindTicketAsync(Command command, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (TicketCodes.Read(command.Code) is not { } read)
            {
                return AccessErrors.CodeInvalid;
            }

            var tickets = db.Tickets.AsNoTracking().Where(t => t.KeyId != null);
            if (read.TicketId is { } id)
            {
                return await tickets.SingleOrDefaultAsync(t => t.Id == id, cancellationToken) is not { } ticket ? AccessErrors.CodeInvalid
                    : !codes.IsRight(ticket.Id, ticket.KeyId!.Value, read.Code, now) ? AccessErrors.CodeExpired
                    : ticket;
            }

            // Digits only: they can belong to any player of this complex who has a match around now.
            var candidates = await tickets
                .Where(t => t.ComplexId == command.ComplexId && t.StartsAt > now.AddDays(-1) && t.StartsAt < now.AddDays(1))
                .ToListAsync(cancellationToken);
            var owners = candidates.Where(t => codes.IsRight(t.Id, t.KeyId!.Value, read.Code, now)).ToList();
            return owners switch
            {
                [var only] => only,
                [] => AccessErrors.CodeInvalid,
                _ => AccessErrors.CodeExpired,   // two players with the same digits: the next ones will differ
            };
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(ScannerRoutes.Scans, async (
                    Request request, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, request.RequestId, request.ComplexId, request.Code?.Trim() ?? string.Empty);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.IsNew ? Results.Json(r.CheckIn, statusCode: StatusCodes.Status201Created) : Results.Ok(r.CheckIn),
                        CustomResults.Problem);
                })
                .ForScanner()
                .RequireRateLimiting(RateLimitPolicies.Scans)
                .Produces<CheckInDto>()
                .Produces<CheckInDto>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
