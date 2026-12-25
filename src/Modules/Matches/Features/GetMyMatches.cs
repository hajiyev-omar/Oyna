using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Matches.Facade;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features;

/// <summary>GET /matches/mine: "Qarşıda" of M-24. Requests that were closed by a full match are not waiting any more.</summary>
internal static class GetMyMatches
{
    internal sealed record InvitationCard : MatchCard
    {
        public InvitationCard(MatchCard card, string invitedBy)
            : base(card) => InvitedBy = invitedBy;

        public string InvitedBy { get; }
    }

    internal sealed record Response(
        IReadOnlyList<MatchCard> Upcoming,
        IReadOnlyList<MatchCard> Requests,
        IReadOnlyList<InvitationCard> Invitations,
        DateTimeOffset ServerTime);

    internal sealed record Query(Guid UserId) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var open = await db.OpenJoins.AsNoTracking()
                .Where(j => j.PlayerId == query.UserId && !j.IsClosed)
                .Where(j => db.Matches.Any(m => m.Id == j.MatchId && m.Status == MatchStatus.Active && m.StartsAt > now))
                .ToListAsync(cancellationToken);
            var inviters = open.Where(j => j.Kind == JoinKind.Invitation).ToDictionary(j => j.MatchId, j => j.CreatedBy);
            var names = await players.GetSummariesAsync([.. inviters.Values.Distinct()], cancellationToken);

            var upcoming = await LoadAsync(db.ActiveMatchesOf(query.UserId, now));
            var requests = await LoadAsync(WithOpen(JoinKind.Request));
            var invitations = await LoadAsync(WithOpen(JoinKind.Invitation));
            return new Response(
                upcoming, requests, [.. invitations.Select(c => new InvitationCard(c, names[inviters[c.Id]].Name))], now);

            IQueryable<Match> WithOpen(JoinKind kind)
            {
                var ids = open.Where(j => j.Kind == kind).Select(j => j.MatchId).ToList();
                return db.Matches.Where(m => ids.Contains(m.Id));
            }

            Task<List<MatchCard>> LoadAsync(IQueryable<Match> matches) => MatchCard.LoadAsync(
                db, matches.OrderBy(m => m.StartsAt).ThenBy(m => m.Id), query.UserId, now, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{MatchRoutes.Matches}/mine", async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForMatches()
                .Produces<Response>();
    }
}
