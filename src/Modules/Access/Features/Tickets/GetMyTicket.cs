using Access.Data;
using Access.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Access.Features.Tickets;

/// <summary>GET /matches/{id}/ticket (M-25, M-25b). The secret may leave early: the phone may have no internet at the field.</summary>
internal static class GetMyTicket
{
    internal sealed record Query(Guid UserId, Guid MatchId) : IQuery<Response>;

    internal sealed record Response(
        Guid Id,
        Guid MatchId,
        string Status,
        DateTimeOffset StartsAt,
        DateTimeOffset OpensAt,
        DateTimeOffset ValidUntil,
        string ComplexName,
        string FieldName,
        CodeDto? Code,
        RevokedDto? Revoked,
        DateTimeOffset? EnteredAt,
        DateTimeOffset ServerTime);

    internal sealed record CodeDto(string Secret, int Digits, int Period);

    internal sealed record RevokedDto(string Reason, DateTimeOffset At);

    internal sealed class Handler(
        AccessDbContext db, IMatchesQueries matches, IPlayersQueries players, TicketCodes codes, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await matches.GetRosterAsync(query.MatchId, cancellationToken) is not { } match)
            {
                return AccessErrors.TicketNotFound;
            }

            // A player who left and came back has two seats: the live one counts.
            var ticket = await db.Tickets.AsNoTracking()
                .Where(t => t.MatchId == query.MatchId && t.PlayerId == query.UserId)
                .OrderBy(t => t.Status == TicketStatus.Revoked).ThenByDescending(t => t.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            var hasSeat = match.Seats.Any(s => s.PlayerId == query.UserId);
            if (ticket is null or { Status: TicketStatus.Revoked } && hasSeat)
            {
                return AccessErrors.NotReady;
            }

            if (ticket is null)
            {
                return AccessErrors.TicketNotFound;
            }

            if (ticket.Status == TicketStatus.Pending
                && (await players.GetSummariesAsync([query.UserId], cancellationToken)).GetValueOrDefault(query.UserId) is { HasPhoto: true })
            {
                return AccessErrors.NotReady;   // the photo is there, its event is on the way
            }

            var enteredAt = await db.CheckIns.EntriesOf(ticket.BookingId)
                .Where(c => c.PlayerId == query.UserId)
                .Select(c => c.DecidedAt)
                .SingleOrDefaultAsync(cancellationToken);
            return new Response(
                ticket.Id,
                ticket.MatchId,
                ticket.Status switch
                {
                    TicketStatus.Pending => "NoPhoto",
                    TicketStatus.Issued => "Active",
                    _ => "Revoked",
                },
                ticket.StartsAt,
                ticket.ValidFrom,
                ticket.ValidUntil,
                match.ComplexName,
                match.FieldName,
                ticket is { Status: TicketStatus.Issued, KeyId: { } keyId }
                    ? new CodeDto(codes.SecretOf(ticket.Id, keyId), TicketCodes.Digits, TicketCodes.PeriodSeconds)
                    : null,
                ticket.RevokedAt is { } revokedAt ? new RevokedDto(ticket.RevokeReason!.Value.ToString(), revokedAt) : null,
                enteredAt,
                clock.GetUtcNow());
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("matches/{id:guid}/ticket", async (
                    Guid id,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    http.Response.Headers.CacheControl = "private, no-store";
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Tickets")
                .RequireAuthorization()
                .Produces<Response>()
                .Produces(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
