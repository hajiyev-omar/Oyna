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
}
