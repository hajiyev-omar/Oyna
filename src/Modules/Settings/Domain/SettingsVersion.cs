using System.Text.Json;
using Settings.Contracts;

namespace Settings.Domain;

/// <summary>
/// One saved version with all values. Rows are never changed: the newest is current, and the history is the difference
/// between neighbours. A trigger refuses UPDATE, DELETE and TRUNCATE.
/// </summary>
internal sealed class SettingsVersion
{
    /// <summary>Primary key: of two admins saving the same next version, one wins.</summary>
    public int Version { get; init; }

    public int FreeCancellationHours { get; init; }

    public int ActiveMatchLimit { get; init; }

    public int HoldMinutes { get; init; }

    public int MinLeadMinutes { get; init; }

    public int EntryOpensMinutes { get; init; }

    public int SecondCaptainHours { get; init; }

    public int NoResultHours { get; init; }

    public int AutoBlockNoShows { get; init; }

    /// <summary>Null only for version 1, the defaults from the migration.</summary>
    public Guid? ChangedBy { get; init; }

    public DateTimeOffset ChangedAt { get; init; }

    public static SettingsVersion Defaults { get; } = new()
    {
        Version = 1,
        FreeCancellationHours = SettingRules.FreeCancellationHours.Default,
        ActiveMatchLimit = SettingRules.ActiveMatchLimit.Default,
        HoldMinutes = SettingRules.HoldMinutes.Default,
        MinLeadMinutes = SettingRules.MinLeadMinutes.Default,
        EntryOpensMinutes = SettingRules.EntryOpensMinutes.Default,
        SecondCaptainHours = SettingRules.SecondCaptainHours.Default,
        NoResultHours = SettingRules.NoResultHours.Default,
        AutoBlockNoShows = SettingRules.AutoBlockNoShows.Default,
        ChangedAt = new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero),
    };

    public SettingsVersion Next(PlatformSettings values, Guid adminId, DateTimeOffset now) => new()
    {
        Version = Version + 1,
        FreeCancellationHours = values.FreeCancellationHours,
        ActiveMatchLimit = values.ActiveMatchLimit,
        HoldMinutes = values.HoldMinutes,
        MinLeadMinutes = values.MinLeadMinutes,
        EntryOpensMinutes = values.EntryOpensMinutes,
        SecondCaptainHours = values.SecondCaptainHours,
        NoResultHours = values.NoResultHours,
        AutoBlockNoShows = values.AutoBlockNoShows,
        ChangedBy = adminId,
        ChangedAt = now,
    };

    public PlatformSettings ToValues() => new(
        FreeCancellationHours,
        ActiveMatchLimit,
        HoldMinutes,
        MinLeadMinutes,
        EntryOpensMinutes,
        SecondCaptainHours,
        NoResultHours,
        AutoBlockNoShows);

    /// <summary>What this version changed, named as in the API.</summary>
    public IReadOnlyList<SettingChange> ChangesSince(SettingsVersion previous)
    {
        var (before, after) = (previous.ToValues(), ToValues());
        return SettingRules.All
            .Where(rule => rule.Read(before) != rule.Read(after))
            .Select(rule => new SettingChange(
                JsonNamingPolicy.CamelCase.ConvertName(rule.Name), rule.Read(before), rule.Read(after)))
            .ToList();
    }
}

internal sealed record SettingChange(string Setting, int OldValue, int NewValue);
