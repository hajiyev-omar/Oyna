using Bookings.Domain;
using Shouldly;

namespace Bookings.UnitTests;

public sealed class BookingsOptionsTests
{
    private static bool IsValid(BookingsOptions options) => new BookingsOptionsValidator().Validate(null, options).Succeeded;

    [Fact]
    public void Defaults_should_be_valid() => IsValid(new BookingsOptions()).ShouldBeTrue();

    [Fact]
    public void The_late_collection_window_must_be_shorter_than_the_lowest_min_lead()
    {
        IsValid(new BookingsOptions { LateCollectionMinutes = 45 }).ShouldBeFalse();
        IsValid(new BookingsOptions { LateCollectionMinutes = 44 }).ShouldBeTrue();
    }

    [Fact]
    public void The_failure_message_names_the_setting()
    {
        var result = new BookingsOptionsValidator().Validate(null, new BookingsOptions { LateCollectionMinutes = 50 });

        result.FailureMessage!.ShouldContain("LateCollectionMinutes");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10_000, true)]
    [InlineData(-1, false)]
    [InlineData(10_001, false)]
    public void Commission_must_be_within_0_and_10000_bps(int bps, bool valid) =>
        IsValid(new BookingsOptions { CommissionBps = bps }).ShouldBe(valid);
}
