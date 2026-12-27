using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Contracts;

namespace Championships.Features;

/// <summary>GET /championships/{id}/games: the four tabs of M-45 and "Növbəti matçınız".</summary>
internal static class GetGames
{
    internal sealed record RowView(
        int Place, TeamName Team, int Played, int Wins, int Draws, int Losses, int GoalsFor, int GoalsAgainst, int Points);

    internal sealed record TableView(string Name, IReadOnlyList<RowView> Rows);

    internal sealed record ScorerView(Guid PlayerId, string Name, TeamName Team, int Goals);

    internal sealed record MyNextGameView(Guid GameId, Guid TeamId);

    internal sealed record Response(
        DateTimeOffset ServerTime,
        IReadOnlyList<TableView> Groups,
        IReadOnlyList<GameView> Games,
        IReadOnlyList<ScorerView> Scorers,
        MyNextGameView? MyNextGame);

    internal sealed record Query(Guid UserId, Guid Id) : IQuery<Response>;

    internal sealed class Handler(ChampionshipsDbContext db, GameViews views, ITeamsQueries teams, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.PublishedAsync(query.Id, cancellationToken) is not { } championship)
            {
                return ChampionshipsErrors.NotFound;
            }

            var read = await views.ReadAsync(query.Id, cancellationToken);
            var now = clock.GetUtcNow();
            return new Response(
                now,
                [
                    .. read.Teams.Where(t => t.GroupNo is not null).GroupBy(t => t.GroupNo!.Value).OrderBy(g => g.Key)
                        .Select(g => new TableView(GamePlan.GroupName(g.Key), RowsOf(g, read))),
                ],
                read.Views,
                [
                    .. read.Games.SelectMany(g => g.Goals).GroupBy(g => (g.PlayerId, g.ApplicationId))
                        .Select(g => new ScorerView(
                            g.Key.PlayerId, read.Players[g.Key.PlayerId].Name, read.Names[g.Key.ApplicationId], g.Sum(p => p.Count)))
                        .OrderByDescending(s => s.Goals).ThenBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.PlayerId),
                ],
                championship.Status == ChampionshipStatus.Cancelled ? null : await MyNextGameAsync(query, read, now, cancellationToken));
        }

        private static RowView[] RowsOf(IGrouping<int, Application> group, ReadGames read) =>
        [
            .. Standings.Of(group.Select(t => t.Id), [.. read.Games.Where(g => g.GroupNo == group.Key)])
                .Select((r, i) => new RowView(
                    i + 1, read.Names[r.TeamId], r.Played, r.Wins, r.Draws, r.Losses, r.GoalsFor, r.GoalsAgainst, r.Points)),
        ];

        /// <summary>For a player of a squad and for the captain of a team here, who need not be in the squad.</summary>
        private async Task<MyNextGameView?> MyNextGameAsync(
            Query query, ReadGames read, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var captainOf = (await teams.GetTeamsOfCaptainAsync(query.UserId, cancellationToken)).Select(t => t.Id).ToHashSet();
            var squadOf = await db.SquadPlayers
                .Where(p => p.ChampionshipId == query.Id && p.PlayerId == query.UserId && !p.IsReleased)
                .Select(p => (Guid?)p.ApplicationId).SingleOrDefaultAsync(cancellationToken);
            var mine = read.Teams.Where(t => t.Id == squadOf || captainOf.Contains(t.TeamId)).OrderByDescending(t => t.Id == squadOf).ToList();
            return (from game in read.Games
                    where game.Result is null && !(game.Slot?.EndsAt <= now)
                    let team = mine.FirstOrDefault(t => game.Has(t.Id))
                    where team is not null
                    orderby game.Slot is null, game.Slot?.StartsAt, game.Number
                    select new MyNextGameView(game.Id, team.TeamId)).FirstOrDefault();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{ChampionshipRoutes.One}/games", async (
                    Guid id, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
