using Bookings.Domain;
using Settings.Contracts;
using Shouldly;

namespace Bookings.UnitTests;

public sealed class BookingHoldTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly BookingsOptions Options = new();
    private static readonly PlatformSettings Platform = new(24, 2, 10, 60, 30, 24, 72, 3);

    private static Booking HoldAt(DateTimeOffset start, int hours = 1) =>
        Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), start, start.AddHours(hours), 6000, Now, Platform, Options).Value;

    [Fact]
    public void Hold_should_create_a_held_match_booking_with_copied_values()
    {
        var start = Now.AddDays(2);

        var booking = HoldAt(start);

        booking.Status.ShouldBe(BookingStatus.Held);
        booking.Kind.ShouldBe(BookingKind.Match);
        booking.Version.ShouldBe(1);
        booking.PriceMinor.ShouldBe(6000);
        booking.CommissionBps.ShouldBe(Options.CommissionBps);
        booking.CancelReason.ShouldBeNull();
        booking.CreatedAt.ShouldBe(Now);
        booking.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Hold_should_keep_the_slot_for_hold_minutes()
    {
        HoldAt(Now.AddDays(2)).HoldExpiresAt.ShouldBe(Now.AddMinutes(10));
    }

    [Fact]
    public void Hold_should_set_free_cancellation_to_24_hours_before_the_start()
    {
        var start = Now.AddDays(2);

        HoldAt(start).FreeCancelUntil.ShouldBe(start.AddHours(-24));
    }

    [Fact]
    public void Hold_should_leave_a_negative_free_cancellation_window_in_the_past_when_booked_late()
    {
        var start = Now.AddHours(5);

        HoldAt(start).FreeCancelUntil.ShouldBe(start.AddHours(-24));
        HoldAt(start).FreeCancelUntil!.Value.ShouldBeLessThan(Now);
    }

    [Fact]
    public void Hold_should_store_the_period_in_utc_whatever_the_offset_of_the_request()
    {
        var start = new DateTimeOffset(2030, 6, 5, 19, 0, 0, TimeSpan.FromHours(4));

        var booking = HoldAt(start);

        booking.Period.LowerBound.ShouldBe(new DateTime(2030, 6, 5, 15, 0, 0, DateTimeKind.Utc));
        booking.Period.UpperBound.ShouldBe(new DateTime(2030, 6, 5, 16, 0, 0, DateTimeKind.Utc));
        booking.Period.LowerBoundIsInclusive.ShouldBeTrue();
        booking.Period.UpperBoundIsInclusive.ShouldBeFalse();
        booking.StartsAt.ShouldBe(start);
        booking.EndsAt.ShouldBe(start.AddHours(1));
    }

    [Fact]
    public void Hold_should_derive_every_timestamp_in_utc_when_the_request_has_an_offset()
    {
        var start = new DateTimeOffset(2030, 6, 5, 19, 0, 0, TimeSpan.FromHours(4));

        var booking = HoldAt(start);

        // Npgsql writes timestamptz only with offset 0, so a derived value with +04:00 would fail on insert.
        booking.HoldExpiresAt!.Value.Offset.ShouldBe(TimeSpan.Zero);
        booking.CollectionDeadline!.Value.Offset.ShouldBe(TimeSpan.Zero);
        booking.FreeCancelUntil!.Value.Offset.ShouldBe(TimeSpan.Zero);
        booking.StartsAt.Offset.ShouldBe(TimeSpan.Zero);
        booking.EndsAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    // ---- F1: collection_deadline = max(start - 3h, created + 30 min) ----

    [Fact]
    public void Deadline_should_be_three_hours_before_the_start_when_the_start_is_far()
    {
        var start = Now.AddHours(10);

        HoldAt(start).CollectionDeadline.ShouldBe(start.AddHours(-3));
    }

    [Fact]
    public void Deadline_should_be_thirty_minutes_after_creation_when_the_start_is_near()
    {
        var start = Now.AddHours(2);   // start - 3h would be in the past

        HoldAt(start).CollectionDeadline.ShouldBe(Now.AddMinutes(30));
    }

    [Fact]
    public void Deadline_should_switch_branch_exactly_at_three_hours_and_thirty_minutes()
    {
        HoldAt(Now.AddMinutes(210)).CollectionDeadline.ShouldBe(Now.AddMinutes(30));      // both branches equal
        HoldAt(Now.AddMinutes(211)).CollectionDeadline.ShouldBe(Now.AddMinutes(31));      // start - 3h wins
        HoldAt(Now.AddMinutes(209)).CollectionDeadline.ShouldBe(Now.AddMinutes(30));      // created + 30 wins
    }

    [Theory]
    [InlineData(60)]
    [InlineData(61)]
    [InlineData(90)]
    [InlineData(209)]
    [InlineData(210)]
    [InlineData(211)]
    [InlineData(600)]
    [InlineData(100_000)]
    public void Deadline_should_always_be_before_the_start_for_every_accepted_start(int minutesFromNow)
    {
        var start = Now.AddMinutes(minutesFromNow);

        HoldAt(start).CollectionDeadline!.Value.ShouldBeLessThan(start);
    }

    // ---- lead time ----

    [Fact]
    public void Hold_should_accept_a_start_exactly_min_lead_minutes_away()
    {
        Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now.AddMinutes(60), Now.AddMinutes(120), 6000, Now, Platform, Options).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Hold_should_reject_a_start_one_second_before_min_lead()
    {
        var start = Now.AddMinutes(60).AddSeconds(-1);

        var result = Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            start, start.AddHours(1), 6000, Now, Platform, Options);

        result.Error.ShouldBe(BookingErrors.TooCloseToStart);
    }

    [Fact]
    public void CheckLeadTime_should_use_the_configured_min_lead()
    {
        var settings = Platform with { MinLeadMinutes = 120 };

        Booking.CheckLeadTime(Now.AddMinutes(119), Now, settings).ShouldBe(BookingErrors.TooCloseToStart);
        Booking.CheckLeadTime(Now.AddMinutes(120), Now, settings).ShouldBeNull();
    }

    [Fact]
    public void Hold_should_reject_a_start_in_the_past()
    {
        var start = Now.AddHours(-1);

        Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            start, start.AddHours(1), 6000, Now, Platform, Options).Error.ShouldBe(BookingErrors.TooCloseToStart);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Hold_should_reject_a_period_that_does_not_end_after_it_starts(int hours)
    {
        var start = Now.AddDays(2);

        Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            start, start.AddHours(hours), 6000, Now, Platform, Options).Error.ShouldBe(BookingErrors.InvalidPeriod);
    }
}
