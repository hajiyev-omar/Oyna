using Bookings.Domain;
using Shouldly;

namespace Bookings.UnitTests;

public sealed class BookingsOptionsTests
{
    private static bool IsValid(BookingsOptions options) => new BookingsOptionsValidator().Validate(null, options).Succeeded;

    [Fact]
    public void Defaults_should_be_valid() => IsValid(new BookingsOptions()).ShouldBeTrue();

    [Fact]
    public void Min_lead_must_be_strictly_greater_than_the_late_collection_window()
    {
        IsValid(new BookingsOptions { MinLeadMinutes = 30, LateCollectionMinutes = 30 }).ShouldBeFalse();
        IsValid(new BookingsOptions { MinLeadMinutes = 20, LateCollectionMinutes = 30 }).ShouldBeFalse();
        IsValid(new BookingsOptions { MinLeadMinutes = 31, LateCollectionMinutes = 30 }).ShouldBeTrue();
    }

    [Fact]
    public void The_failure_message_names_the_setting()
    {
        var result = new BookingsOptionsValidator().Validate(null, new BookingsOptions { MinLeadMinutes = 10 });

        result.FailureMessage!.ShouldContain("MinLeadMinutes");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10_000, true)]
    [InlineData(-1, false)]
    [InlineData(10_001, false)]
    public void Commission_must_be_within_0_and_10000_bps(int bps, bool valid) =>
        IsValid(new BookingsOptions { CommissionBps = bps }).ShouldBe(valid);

    [Fact]
    public void Hold_minutes_and_collecting_limit_must_be_positive()
    {
        IsValid(new BookingsOptions { HoldMinutes = 0 }).ShouldBeFalse();
        IsValid(new BookingsOptions { MaxCollectingPerCaptain = 0 }).ShouldBeFalse();
    }
}
