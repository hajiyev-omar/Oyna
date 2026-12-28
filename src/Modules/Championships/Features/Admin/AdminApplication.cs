using Championships.Domain;
using Identity.Contracts;
using Players.Contracts;
using Teams.Contracts;

namespace Championships.Features.Admin;

internal enum SquadProblem
{
    LeftTeam,
    Blocked,
}

internal sealed record SquadProblemView(Guid PlayerId, string Name, string Problem);

/// <param name="Id">Who applied: the team can have another captain by now.</param>
internal sealed record ApplicantView(Guid Id, string Name);

/// <summary>One line of A-13.</summary>
internal record AdminApplication(
    Guid Id,
    TeamName Team,
    int? Rating,
    bool IsNew,
    ApplicantView Captain,
    string Status,
    int? Place,
    DateTimeOffset AppliedAt,
    DateTimeOffset? DecidedAt,
    string? RejectReason,
    IReadOnlyList<SquadProblemView> SquadProblems);

/// <summary>"Bax" of A-13.</summary>
internal sealed record AdminApplicationWithSquad : AdminApplication
{
    public AdminApplicationWithSquad(AdminApplication row, IReadOnlyList<PlayerView> squad)
        : base(row) => Squad = squad;

    /// <summary>By name.</summary>
    public IReadOnlyList<PlayerView> Squad { get; }
}

internal sealed class AdminApplications(ITeamsQueries teams, IPlayersQueries players, IIdentityQueries identity, TimeProvider clock)
{
    /// <param name="applications">Of one championship, with their squads.</param>
    public async Task<IReadOnlyList<AdminApplicationWithSquad>> ReadAsync(
        Championship championship, IReadOnlyList<Application> applications, CancellationToken cancellationToken)
    {
        var everybody = applications.SelectMany(a => a.Squad).Select(p => p.PlayerId).Distinct().ToList();
        var cards = await teams.GetCardsAsync([.. applications.Select(a => a.TeamId).Distinct()], cancellationToken);
        var summaries = await players.GetSummariesAsync(
            [.. everybody.Union(applications.Select(a => a.CaptainId))], cancellationToken);
        var blocked = await identity.FindBlockedAtAsync(everybody, clock.GetUtcNow(), cancellationToken);
        return [.. applications.Select(Of)];

        AdminApplicationWithSquad Of(Application application)
        {
            var team = cards[application.TeamId];
            return new AdminApplicationWithSquad(
                new AdminApplication(
                    application.Id,
                    new TeamName(team.Id, team.Name),
                    team.Rating,
                    team.IsNew,
                    new ApplicantView(application.CaptainId, summaries[application.CaptainId].Name),
                    application.Status.ToString(),
                    application.Place,
                    application.AppliedAt,
                    application.DecidedAt,
                    application.RejectReason,
                    // Later the squad plays as it is, and an application that is over needs no warning.
                    championship.CheckDecidable() is null && application.IsActive ? [.. ProblemsOf(application, team)] : []),
                [
                    .. application.Squad.Select(p => PlayerView.Of(p.PlayerId, summaries[p.PlayerId]))
                        .OrderBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Id),
                ]);
        }

        IEnumerable<SquadProblemView> ProblemsOf(Application application, TeamCard team) =>
            from id in application.Squad.Select(p => p.PlayerId)
            let problem = !team.Players.Contains(id) ? SquadProblem.LeftTeam
                : blocked.Contains(id) ? SquadProblem.Blocked
                : (SquadProblem?)null
            where problem is not null
            orderby summaries[id].Name, id
            select new SquadProblemView(id, summaries[id].Name, problem.Value.ToString());
    }
}
