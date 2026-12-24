namespace Settings.Contracts;

/// <summary>
/// Read-only facade of Settings for other modules. Ask it once per command and store what the new booking or match
/// needs: a later change must not touch it.
/// </summary>
public interface ISettingsQueries
{
    /// <summary>The latest version, always from the database.</summary>
    Task<PlatformSettings> GetCurrentAsync(CancellationToken cancellationToken);
}

/// <param name="FreeCancellationHours">Cancelling or leaving is free until this long before the match.</param>
/// <param name="ActiveMatchLimit">Active matches of one player at one time.</param>
/// <param name="HoldMinutes">How long a slot is held while the match is being created.</param>
/// <param name="MinLeadMinutes">A slot can be taken no later than this before its start.</param>
/// <param name="EntryOpensMinutes">Entry opens this long before the match.</param>
/// <param name="SecondCaptainHours">The first score becomes final when the second captain is silent this long.</param>
/// <param name="NoResultHours">With no score this long after the match there is no result.</param>
/// <param name="AutoBlockNoShows">No-shows in 30 days that block a player.</param>
public sealed record PlatformSettings(
    int FreeCancellationHours,
    int ActiveMatchLimit,
    int HoldMinutes,
    int MinLeadMinutes,
    int EntryOpensMinutes,
    int SecondCaptainHours,
    int NoResultHours,
    int AutoBlockNoShows);
