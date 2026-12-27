using System.ComponentModel;
using Championships.Data;
using Championships.Domain;
using Championships.Features.Applications;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Contracts;

namespace Championships.Features;

/// <summary>GET /championships/{id}: M-43 with "is my team suitable".</summary>
internal static class GetChampionship
{
    internal sealed record ComplexView(Guid Id, string Name, string Address);

    internal sealed record RequirementView(string Code, bool IsMet, int? Needed, int? Current);

    internal sealed record MyTeam(
        Guid Id, string Name, IReadOnlyList<RequirementView> Requirements, string? CannotApply, MyApplicationView? Application);

    internal sealed record Response : ChampionshipCard
    {
        public Response(ChampionshipCard card)
            : base(card)
        {
        }

        public required int? PlannedGroups { get; init; }

        public required int SquadSize { get; init; }

        public required int? MinTeamRating { get; init; }

        public required long? EntryFeeMinor { get; init; }

        public required IReadOnlyList<ComplexView> Complexes { get; init; }

        public required string? CancelReason { get; init; }

        public required DrawView? Draw { get; init; }

        /// <summary>Teams the caller is the captain of.</summary>
        public required IReadOnlyList<TeamName> MyTeams { get; init; }

        public required MyTeam? Team { get; init; }
    }

    internal sealed record Query(Guid UserId, Guid Id, Guid? TeamId) : IQuery<Response>;

    internal sealed class Handler(
        ChampionshipsDbContext db, ChampionshipViews views, ITeamsQueries teams, IFieldsQueries fields, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.PublishedAsync(query.Id, cancellationToken) is not { } championship)
            {
                return ChampionshipsErrors.NotFound;
            }

            var mine = await teams.GetTeamsOfCaptainAsync(query.UserId, cancellationToken);
            if (query.TeamId is not null && mine.All(t => t.Id != query.TeamId))
            {
                return ChampionshipsErrors.NotCaptain;
            }

            var now = clock.GetUtcNow();
            var approved = await db.ApprovedAsync([championship.Id], cancellationToken);
            var complexes = await fields.GetComplexesAsync(championship.ComplexIds, cancellationToken);
            var places = await ChampionshipCard.PlacesAsync(teams, [championship], cancellationToken);
            return new Response(ChampionshipCard.Of(championship, approved.GetValueOrDefault(championship.Id), places, now))
            {
                PlannedGroups = championship.PlaySystem == PlaySystem.GroupsPlayOff ? GroupPlan.GroupsFor(championship.Places!.Value) : null,
                SquadSize = championship.SquadSize!.Value,
                MinTeamRating = championship.MinTeamRating,
                EntryFeeMinor = championship.EntryFeeMinor,
                Complexes = [.. complexes.Select(c => new ComplexView(c.Id, c.Name, c.Address))],
                CancelReason = championship.CancelReason,
                Draw = await views.DrawAsync(championship, cancellationToken),
                MyTeams = [.. mine.Select(t => new TeamName(t.Id, t.Name))],
                Team = await TeamAsync(championship, mine, query.TeamId, now, cancellationToken),
            };
        }

        /// <summary>The team that was asked for; otherwise the first one that can apply or has an application, otherwise the first.</summary>
        private async Task<MyTeam?> TeamAsync(
            Championship championship, IReadOnlyList<TeamCard> mine, Guid? teamId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (mine.Count == 0)
            {
                return null;
            }

            var ids = mine.Select(t => t.Id).ToList();
            var applications = (await db.Applications.AsNoTracking()
                    .Where(a => a.ChampionshipId == championship.Id && ids.Contains(a.TeamId))
                    .Include(a => a.Squad)
                    .ToListAsync(cancellationToken))
                .GroupBy(a => a.TeamId)
                // An active one is always the last; the clock can show the same moment for two.
                .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.IsActive).ThenByDescending(a => a.AppliedAt).First());
            var entries = await db.EntriesAsync([championship.Id], mine, cancellationToken);
            var team = teamId is not null
                ? mine.Single(t => t.Id == teamId)
                : mine.FirstOrDefault(t => applications.ContainsKey(t.Id) || entries.Check(championship, t, now).Obstacle is null) ?? mine[0];

            var (requirements, obstacle) = entries.Check(championship, team, now);
            return new MyTeam(
                team.Id,
                team.Name,
                [.. requirements.Select(r => new RequirementView(r.Code.ToString(), r.IsMet, r.Needed, r.Current))],
                obstacle?.ToString(),
                applications.TryGetValue(team.Id, out var last) ? MyApplicationView.Of(last) : null);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChampionshipRoutes.One, async (
                    Guid id,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("One of myTeams")] Guid? teamId = null) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id, teamId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
