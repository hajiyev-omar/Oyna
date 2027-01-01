using Bookings.Domain;
using Shouldly;

namespace Bookings.UnitTests;

public sealed class SpanTests
{
    private static DateTimeOffset At(double hour) => new DateTimeOffset(2030, 6, 7, 0, 0, 0, TimeSpan.Zero).AddHours(hour);

    private static Span S(double from, double to) => new(At(from), At(to));

    [Fact]
    public void What_is_left_should_be_the_pieces_between_the_others()
    {
        S(10, 20).Without([]).ShouldBe([S(10, 20)]);
        S(10, 20).Without([S(15, 16), S(12, 13), S(12.5, 14)]).ShouldBe([S(10, 12), S(14, 15), S(16, 20)]);
        S(10, 20).Without([S(8, 11), S(19, 22)]).ShouldBe([S(11, 19)]);
        S(10, 20).Without([S(9, 10), S(20, 21), S(22, 23)]).ShouldBe([S(10, 20)]);
        S(10, 20).Without([S(10, 20)]).ShouldBeEmpty();
        S(10, 20).Without([S(5, 30), S(12, 13)]).ShouldBeEmpty();
    }

    [Fact]
    public void Neighbours_should_have_nothing_in_common()
    {
        S(10, 12).Overlaps(S(12, 13)).ShouldBeFalse();
        S(10, 12).Common(S(12, 13)).ShouldBeNull();
        S(10, 12).Common(S(11, 13)).ShouldBe(S(11, 12));
        S(10, 12).Common(S(9, 13)).ShouldBe(S(10, 12));
    }

    [Fact]
    public void Half_hours_should_be_counted_from_the_hour()
    {
        S(10, 11.5).Steps().ShouldBe([At(10), At(10.5), At(11)]);
        Span.CurrentStep(At(10).AddMinutes(44)).ShouldBe(At(10.5));
        Span.CurrentStep(At(10.5)).ShouldBe(At(10.5));
        (Span.IsOnStep(At(10.5)), Span.IsOnStep(At(10.25)), Span.IsOnStep(At(10.5).AddTicks(1))).ShouldBe((true, false, false));
    }
}
