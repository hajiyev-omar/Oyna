using SharedKernel;
using Teams.Contracts;

namespace Championships.Domain;

internal sealed record RatedTeam(Guid Id, int Rating);

/// <param name="Order">1 is the strongest.</param>
/// <param name="GroupNo">1 is A. Null in a play-off.</param>
internal sealed record DrawnTeam(Guid Id, int Order, int? GroupNo);

/// <summary>
/// Even groups by rating. Only the teams, their ratings and the number of places count: no chance and no clock, so the same input
/// always gives the same groups.
/// </summary>
internal static class GroupPlan
{
    private const int GroupSize = 4;
    private const int SmallestGroup = 3;

    public static int GroupsFor(int places) => places / GroupSize;

    /// <param name="teams">In any order.</param>
    public static Result<IReadOnlyList<DrawnTeam>> Deal(PlaySystem system, int places, IReadOnlyCollection<RatedTeam> teams)
    {
        var needed = system switch
        {
            PlaySystem.GroupsPlayOff => 2 * SmallestGroup,
            PlaySystem.PlayOff => 4,
            _ => 3,
        };
        if (teams.Count < needed)
        {
            return ChampionshipsErrors.NotEnoughTeams(needed);
        }

        var groups = system == PlaySystem.GroupsPlayOff ? GroupsFor(places) : 1;
        while (groups > 1 && teams.Count < groups * SmallestGroup)
        {
            groups /= 2;
        }

        return Result.Success<IReadOnlyList<DrawnTeam>>(
        [
            .. teams.OrderByDescending(t => t.Rating).ThenBy(t => t.Id)
                .Select((team, i) => new DrawnTeam(team.Id, i + 1, system == PlaySystem.PlayOff ? null : Snake(i, groups) + 1)),
        ]);
    }

    /// <param name="approved">Every approved application.</param>
    /// <param name="cards">Their teams.</param>
    public static Result Form(
        Championship championship,
        IReadOnlyCollection<Application> approved,
        IReadOnlyDictionary<Guid, TeamCard> cards,
        DateTimeOffset now)
    {
        var drawn = Deal(
            championship.PlaySystem!.Value,
            championship.Places!.Value,
            [.. approved.Select(a => new RatedTeam(a.TeamId, cards[a.TeamId].RatingForOrder))]);
        if (drawn.IsFailure)
        {
            return drawn;
        }

        foreach (var team in drawn.Value)
        {
            approved.Single(a => a.TeamId == team.Id).SetDraw(team, cards[team.Id].Rating);
        }

        championship.SetGroupsFormed(now);
        return Result.Success();
    }

    /// <summary>A B C D, D C B A, A B C D: the strongest of a round meets the weakest of the next one.</summary>
    private static int Snake(int index, int groups)
    {
        var (round, position) = Math.DivRem(index, groups);
        return round % 2 == 0 ? position : groups - 1 - position;
    }
}
