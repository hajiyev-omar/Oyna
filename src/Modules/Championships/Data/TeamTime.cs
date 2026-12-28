using Championships.Domain;
using NpgsqlTypes;

namespace Championships.Data;

/// <summary>When a team plays, or will play if Bookings agrees. Written by <see cref="GameStore"/> from the games, for the constraint.</summary>
internal sealed class TeamTime
{
    public Guid GameId { get; init; }

    public Guid TeamId { get; init; }

    public bool IsPending { get; init; }

    public Guid ChampionshipId { get; init; }

    public NpgsqlRange<DateTime> Period { get; init; }

    /// <summary>For the teams that are known, both the current time and the one that is asked for.</summary>
    public static IEnumerable<TeamTime> Of(Tournament tournament, Game game) =>
        from team in new[] { tournament.TeamIdOf(game.ApplicationA), tournament.TeamIdOf(game.ApplicationB) }
        where team is not null
        from time in new[] { (IsPending: false, game.Slot), (IsPending: true, Slot: game.Pending) }
        where time.Slot is not null
        select new TeamTime
        {
            GameId = game.Id,
            TeamId = team.Value,
            IsPending = time.IsPending,
            ChampionshipId = tournament.Championship.Id,
            Period = PeriodOf(time.Slot),
        };

    public static NpgsqlRange<DateTime> PeriodOf(GameSlot slot) => new(slot.StartsAt.UtcDateTime, true, slot.EndsAt.UtcDateTime, false);
}
