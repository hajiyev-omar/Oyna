using Common.Text;
using Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features;

/// <summary>What the caller is to a team or, after an invitation, the invited player.</summary>
internal enum Membership
{
    None,
    RequestSent,
    Invited,
    Member,
}

internal sealed record MembershipResponse(string Membership)
{
    public static MembershipResponse Of(Membership membership) => new(membership.ToString());
}

internal sealed record TeamMember(Guid Id, string Name, string Position, int? Rating, bool IsNew, string Role);

/// <summary>Rated matches with their results as they are now, from the rating log.</summary>
internal sealed record TeamRecord(int Matches, int Wins, int Draws, int Losses, IReadOnlyList<string> Last);

internal sealed record MyPart(string Membership, string? Role, int? RequestCount);

/// <summary>The page of a team (M-31, M-32), also the answer of every change of the team itself.</summary>
internal sealed record TeamView(
    Guid Id,
    string Name,
    string District,
    string Format,
    string JoinPolicy,
    DateTimeOffset? LogoUpdatedAt,
    int? Rating,
    bool IsNew,
    int? Place,
    TeamRecord Record,
    int MemberCount,
    int MaxMembers,
    IReadOnlyList<TeamMember> Members,
    MyPart Me,
    DateTimeOffset CreatedAt)
{
    private const int LastMatches = 5;

    public static async Task<TeamView?> LoadAsync(
        TeamsDbContext db, IPlayersQueries players, Guid teamId, Guid userId, int newMatches, CancellationToken cancellationToken)
    {
        var team = await db.Teams.AsNoTracking().SingleOrDefaultAsync(t => t.Id == teamId, cancellationToken);
        if (team is null)
        {
            return null;
        }

        var members = await db.Members.AsNoTracking().Where(m => m.TeamId == teamId).ToListAsync(cancellationToken);
        var summaries = await players.GetSummariesAsync([.. members.Select(m => m.PlayerId)], cancellationToken);
        return new TeamView(
            team.Id,
            team.Name,
            team.District,
            team.Format,
            team.JoinPolicy.ToString(),
            team.LogoUpdatedAt,
            team.VisibleRating(newMatches),
            team.IsNew(newMatches),
            team.IsNew(newMatches) ? null : await db.Teams.PlaceOfAsync(team, newMatches, cancellationToken),
            await RecordAsync(db, teamId, cancellationToken),
            members.Count,
            Roster.MaxMembers,
            [
                .. members.OrderBy(m => m.Role).ThenBy(m => m.JoinedAt).ThenBy(m => m.PlayerId).Select(m =>
                {
                    var player = summaries[m.PlayerId];   // joining needs a profile, and profiles are never deleted
                    return new TeamMember(m.PlayerId, player.Name, player.Position, player.Rating, player.IsNew, m.Role.ToString());
                }),
            ],
            await MeAsync(db, teamId, userId, members.SingleOrDefault(m => m.PlayerId == userId)?.Role, cancellationToken),
            team.CreatedAt);
    }

    private static async Task<TeamRecord> RecordAsync(TeamsDbContext db, Guid teamId, CancellationToken cancellationToken)
    {
        var log = db.RatingChanges.AsNoTracking().Where(c => c.TeamId == teamId);
        var matches = log.Where(c => c.Result != null && !log.Any(l => l.MatchId == c.MatchId && l.ResultNo > c.ResultNo));
        var counts = await matches.GroupBy(c => c.Result!.Value)
            .Select(g => new { Result = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Result, g => g.Count, cancellationToken);
        // A corrected match stays where it was.
        var last = await matches
            .OrderByDescending(c => log.Where(l => l.MatchId == c.MatchId).Min(l => l.At))
            .ThenByDescending(c => log.Where(l => l.MatchId == c.MatchId).Min(l => l.Id))
            .Take(LastMatches).Select(c => c.Result!.Value).ToListAsync(cancellationToken);
        return new TeamRecord(
            counts.Values.Sum(),
            counts.GetValueOrDefault(MatchResult.Win),
            counts.GetValueOrDefault(MatchResult.Draw),
            counts.GetValueOrDefault(MatchResult.Loss),
            [.. last.Select(r => r.ToString())]);
    }

    private static async Task<MyPart> MeAsync(
        TeamsDbContext db, Guid teamId, Guid userId, TeamRole? role, CancellationToken cancellationToken)
    {
        if (role is not null)
        {
            int? requests = role is TeamRole.Captain or TeamRole.Deputy
                ? await db.OpenJoins.CountAsync(j => j.TeamId == teamId && j.Kind == JoinKind.Request, cancellationToken)
                : null;
            return new MyPart(nameof(Features.Membership.Member), role.ToString(), requests);
        }

        var open = await db.OpenJoins.AsNoTracking()
            .SingleOrDefaultAsync(j => j.TeamId == teamId && j.PlayerId == userId, cancellationToken);
        var membership = open?.Kind switch
        {
            JoinKind.Request => Features.Membership.RequestSent,
            JoinKind.Invitation => Features.Membership.Invited,
            _ => Features.Membership.None,
        };
        return new MyPart(membership.ToString(), Role: null, RequestCount: null);
    }
}

internal static class TeamQueries
{
    /// <summary>The place of a rated team among <paramref name="teams"/>: highest rating first, equal ratings by id.</summary>
    public static async Task<int> PlaceOfAsync(
        this IQueryable<Team> teams, Team team, int newMatches, CancellationToken cancellationToken) =>
        1 + await teams.Where(Team.Rated(newMatches)).CountAsync(
            t => t.Rating > team.Rating || (t.Rating == team.Rating && t.Id.CompareTo(team.Id) < 0), cancellationToken);

    /// <summary>Absent teams have no members, which cannot happen: the captain stays.</summary>
    public static async Task<Dictionary<Guid, int>> MemberCountsAsync(
        this TeamsDbContext db, IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken) =>
        await db.Members.Where(m => teamIds.Contains(m.TeamId))
            .GroupBy(m => m.TeamId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

    public static async Task<bool> HasProfileAsync(
        this IPlayersQueries players, Guid userId, CancellationToken cancellationToken) =>
        (await players.GetSummariesAsync([userId], cancellationToken)).ContainsKey(userId);
}

/// <summary>What creating and changing a team have in common.</summary>
internal interface ITeamForm
{
    string Name { get; }

    string District { get; }

    string Format { get; }

    string JoinPolicy { get; }

    /// <summary>Only after validation.</summary>
    TeamDetails ToDetails() => new(NameText.Clean(Name), District, Format, Enum.Parse<JoinPolicy>(JoinPolicy));
}

internal sealed class TeamFormRules : AbstractValidator<ITeamForm>
{
    public TeamFormRules()
    {
        RuleFor(f => f.Name).Must(TeamName.IsValid)
            .WithMessage($"The name is {TeamName.MinLength} to {TeamName.MaxLength} letters, digits, spaces, - ' . and &");
        RuleFor(f => f.District).Must(Districts.All.Contains).WithMessage(TeamsErrors.InvalidDistrict.Description);
        RuleFor(f => f.Format).Must(Team.Formats.Contains)
            .WithMessage($"The format is one of: {string.Join(", ", Team.Formats)}.");
        RuleFor(f => f.JoinPolicy).Must(p => ExactEnum.Parse<JoinPolicy>(p) is not null)
            .WithMessage($"The join policy is one of: {string.Join(", ", Enum.GetNames<JoinPolicy>())}.");
    }
}

internal static class TeamRoutes
{
    public const string Teams = "teams";
    public const string One = "teams/{id:guid}";

    public static RouteHandlerBuilder ForTeams(this RouteHandlerBuilder route) =>
        route.WithTags("Teams").RequireAuthorization().Produces(StatusCodes.Status401Unauthorized);

    public static RouteHandlerBuilder ForRoster(this RouteHandlerBuilder route) =>
        route.WithTags("Team roster")
            .RequireAuthorization()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
