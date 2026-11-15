using Bookings.Domain;
using Shouldly;

namespace Bookings.UnitTests;

public sealed class HoldRequestHashTests
{
    private static readonly Guid Field = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2030, 6, 5, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_same_moment_with_a_different_offset_is_the_same_request()
    {
        var local = new DateTimeOffset(2030, 6, 5, 19, 0, 0, TimeSpan.FromHours(4));

        HoldRequestHash.Compute(Field, Start, Start.AddHours(1))
            .ShouldBe(HoldRequestHash.Compute(Field, local, local.AddHours(1)));
    }

    [Fact]
    public void A_different_field_or_period_is_a_different_request()
    {
        var baseline = HoldRequestHash.Compute(Field, Start, Start.AddHours(1));

        HoldRequestHash.Compute(Guid.NewGuid(), Start, Start.AddHours(1)).ShouldNotBe(baseline);
        HoldRequestHash.Compute(Field, Start.AddHours(1), Start.AddHours(2)).ShouldNotBe(baseline);
        HoldRequestHash.Compute(Field, Start, Start.AddHours(2)).ShouldNotBe(baseline);
    }
}
