using Settings.Contracts;
using Settings.Domain;
using Settings.Features;
using Shouldly;

namespace Settings.UnitTests;

public sealed class SettingsTests
{
    private static readonly PlatformSettings Defaults = SettingsVersion.Defaults.ToValues();

    private static readonly SaveSettings.Command Valid = new(Guid.NewGuid(), 1, 24, 2, 10, 75, 30, 24, 72, 3);

    private static string? ErrorOf(SaveSettings.Command command) =>
        new SaveSettings.Validator().Validate(command).Errors.FirstOrDefault()?.PropertyName;

    [Fact]
    public void Defaults_should_be_the_values_of_the_core_document() =>
        Defaults.ShouldBe(new PlatformSettings(24, 2, 10, 60, 30, 24, 72, 3));

    [Theory]
    [InlineData("FreeCancellationHours", 0, 168)]
    [InlineData("ActiveMatchLimit", 1, 10)]
    [InlineData("HoldMinutes", 5, 30)]
    [InlineData("MinLeadMinutes", 55, 1440)]
    [InlineData("EntryOpensMinutes", 10, 120)]
    [InlineData("SecondCaptainHours", 1, 72)]
    [InlineData("NoResultHours", 24, 168)]
    [InlineData("AutoBlockNoShows", 1, 20)]
    public void Each_value_should_be_accepted_at_both_edges_and_refused_outside_or_missing(string name, int min, int max)
    {
        ErrorOf(With(name, min)).ShouldBeNull();
        ErrorOf(With(name, max)).ShouldBeNull();
        ErrorOf(With(name, min - 1)).ShouldBe(name);
        ErrorOf(With(name, max + 1)).ShouldBe(name);
        ErrorOf(With(name, null)).ShouldBe(name);
    }

    [Theory]
    [InlineData(5, 49, false)]
    [InlineData(5, 50, true)]
    [InlineData(30, 74, false)]
    [InlineData(30, 75, true)]
    public void The_lead_should_leave_45_minutes_after_the_hold(int hold, int lead, bool valid) =>
        ErrorOf(Valid with { HoldMinutes = hold, MinLeadMinutes = lead }).ShouldBe(valid ? null : "MinLeadMinutes");

    [Fact]
    public void The_version_is_required() => ErrorOf(Valid with { Version = null }).ShouldBe("Version");

    [Fact]
    public void Changes_should_name_only_what_differs()
    {
        var next = SettingsVersion.Defaults.Next(
            Defaults with { AutoBlockNoShows = 4, HoldMinutes = 15 }, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        next.Version.ShouldBe(2);
        next.ChangesSince(SettingsVersion.Defaults).ShouldBe(
            [new SettingChange("holdMinutes", 10, 15), new SettingChange("autoBlockNoShows", 3, 4)]);
    }

    [Fact]
    public void Every_value_should_reach_the_next_version()
    {
        var values = new PlatformSettings(1, 2, 3, 4, 5, 6, 7, 8);

        SettingsVersion.Defaults.Next(values, Guid.NewGuid(), DateTimeOffset.UnixEpoch).ToValues().ShouldBe(values);
    }

    private static SaveSettings.Command With(string name, int? value)
    {
        var copy = Valid with { };
        typeof(SaveSettings.Command).GetProperty(name)!.SetValue(copy, value);
        return copy;
    }
}
