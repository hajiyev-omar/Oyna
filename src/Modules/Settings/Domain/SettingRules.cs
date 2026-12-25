using Settings.Contracts;

namespace Settings.Domain;

/// <summary>One setting of A-16: its range, its default and how to read it.</summary>
internal sealed record SettingRule(string Name, int Min, int Max, int Default, Func<PlatformSettings, int> Read);

/// <summary>The only place with ranges and defaults: the validator, the CHECK constraints and version 1 come from it.</summary>
internal static class SettingRules
{
    /// <summary>
    /// A match created in the last minute of its hold has 30 minutes to gather players, and 15 are left before the start.
    /// So the gathering deadline of Matches is always before the start.
    /// </summary>
    public const int LeadAfterHold = 45;

    public static readonly SettingRule FreeCancellationHours =
        new(nameof(PlatformSettings.FreeCancellationHours), 0, 168, 24, s => s.FreeCancellationHours);

    public static readonly SettingRule ActiveMatchLimit =
        new(nameof(PlatformSettings.ActiveMatchLimit), 1, 10, 2, s => s.ActiveMatchLimit);

    public static readonly SettingRule HoldMinutes =
        new(nameof(PlatformSettings.HoldMinutes), 5, 30, 10, s => s.HoldMinutes);

    /// <summary>Also at least <see cref="HoldMinutes"/> + <see cref="LeadAfterHold"/>, which one range cannot say.</summary>
    public static readonly SettingRule MinLeadMinutes =
        new(nameof(PlatformSettings.MinLeadMinutes), 45, 1440, 60, s => s.MinLeadMinutes);

    public static readonly SettingRule EntryOpensMinutes =
        new(nameof(PlatformSettings.EntryOpensMinutes), 10, 120, 30, s => s.EntryOpensMinutes);

    public static readonly SettingRule SecondCaptainHours =
        new(nameof(PlatformSettings.SecondCaptainHours), 1, 72, 24, s => s.SecondCaptainHours);

    public static readonly SettingRule NoResultHours =
        new(nameof(PlatformSettings.NoResultHours), 24, 168, 72, s => s.NoResultHours);

    public static readonly SettingRule AutoBlockNoShows =
        new(nameof(PlatformSettings.AutoBlockNoShows), 1, 20, 3, s => s.AutoBlockNoShows);

    /// <summary>In the order of the contract.</summary>
    public static readonly IReadOnlyList<SettingRule> All =
    [
        FreeCancellationHours, ActiveMatchLimit, HoldMinutes, MinLeadMinutes,
        EntryOpensMinutes, SecondCaptainHours, NoResultHours, AutoBlockNoShows,
    ];
}
