using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features.Joining;

/// <summary>GET /match-invites/{code}: the page behind the link (M-19b), without sign-in. The code is the secret.</summary>
internal static class GetInvite
{
    internal sealed record Response(
        string Code,
        Guid MatchId,
        string CaptainName,
        string Status,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        FieldView Field,
        int Capacity,
        int TakenSeats);

    internal sealed record Query(string Code) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var code = InviteCodes.Parse(query.Code);
            var match = code is null ? null
                : await db.Matches.AsNoTracking().SingleOrDefaultAsync(m => m.InviteCode == code, cancellationToken);
            if (match is null)
            {
                return MatchesErrors.InviteNotFound;
            }

            var shown = match.Status == MatchStatus.Cancelled ? SeatStatus.Released : SeatStatus.Taken;
            return new Response(
                InviteCodes.Prefix + match.InviteCode,
                match.Id,
                (await players.FindAsync(match.CaptainId, cancellationToken))!.Name,
                match.StatusAt(clock.GetUtcNow()).ToString(),
                match.StartsAt,
                match.EndsAt,
                FieldView.Of(match),
                match.Capacity,
                await db.Seats.CountAsync(s => s.MatchId == match.Id && s.Status == shown, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(MatchRoutes.Invite, async (
                    string code, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(code), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Match lobby")
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.InviteCodes)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
