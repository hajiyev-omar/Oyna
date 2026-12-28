using Teams.Contracts;

namespace Championships.Domain;

internal enum RequirementCode
{
    FreePlayers,
    RosterSize,
    TeamRating,
    CorporateTeam,
}

internal sealed record Requirement(RequirementCode Code, bool IsMet, int? Needed, int? Current);

internal enum ApplyObstacle
{
    RegistrationClosed,
    AlreadyApplied,
    Full,
    RequirementsNotMet,
}

/// <summary>"Is my team suitable" of M-43.</summary>
internal static class Suitability
{
    /// <param name="taken">Players of waiting and approved squads of other teams in this championship.</param>
    public static IReadOnlyList<Requirement> Of(Championship championship, TeamCard team, IReadOnlySet<Guid> taken)
    {
        var size = championship.SquadSize!.Value;
        var free = team.Players.Count(p => !taken.Contains(p));
        var requirements = new List<Requirement>
        {
            new(RequirementCode.FreePlayers, free >= size, size, free),
            new(RequirementCode.RosterSize, team.Players.Count >= size, size, team.Players.Count),
        };
        if (championship.MinTeamRating is { } rating)
        {
            // Not met by a new team, whatever its hidden rating is.
            requirements.Add(new Requirement(RequirementCode.TeamRating, team.Rating >= rating, rating, team.Rating));
        }

        if (championship.CorporateOnly)
        {
            requirements.Add(new Requirement(RequirementCode.CorporateTeam, IsMet: false, null, null));   // there are none yet
        }

        return requirements;
    }

    /// <summary>The first reason why the captain cannot apply now, or null.</summary>
    public static ApplyObstacle? ObstacleOf(
        Championship championship, int approved, bool hasApplied, IReadOnlyList<Requirement> requirements, DateTimeOffset now) =>
        !championship.IsRegistrationOpen(now) ? ApplyObstacle.RegistrationClosed
        : hasApplied ? ApplyObstacle.AlreadyApplied
        : approved >= championship.Places ? ApplyObstacle.Full
        : requirements.Any(r => !r.IsMet) ? ApplyObstacle.RequirementsNotMet
        : null;
}
