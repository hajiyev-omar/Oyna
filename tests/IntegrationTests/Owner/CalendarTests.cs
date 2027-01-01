using System.Net;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-04 and O-05: the rights, the calendar, its numbers and one booking.</summary>
[Collection(PostgresCollection.Name)]
public sealed class CalendarTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly OwnerHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- rights ----

    [Fact]
    public async Task Everybody_should_see_only_the_complexes_where_they_own_or_manage()
    {
        (await PlacesAsync(_harness.Owner)).ShouldBe($"{_harness.Complex.Id} Owner 2");
        (await PlacesAsync(_harness.Manager)).ShouldBe($"{_harness.Complex.Id} Manager 2");
        (await PlacesAsync(_harness.Scanner)).ShouldBe(string.Empty);
        (await PlacesAsync(_harness.Stranger)).ShouldNotContain(_harness.Complex.Id.ToString());
        (await _harness.Matches.Api.ClientFor(_harness.Complex.OwnerId, Roles.Player).GetAsync($"{Panel}/workplaces"))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Without the role Owner the complexes do not count, and a manager who was removed is a stranger at once.
        (await PlacesAsync(_harness.Matches.Api.ClientFor(_harness.Complex.OwnerId, Roles.Staff))).ShouldBe(string.Empty);
        await _harness.Matches.ExecuteAsync($"UPDATE access.staff SET removed_at = now() WHERE complex_id = '{_harness.Complex.Id}'");
        (await PlacesAsync(_harness.Manager)).ShouldBe(string.Empty);
        await ShouldFailAsync(await _harness.GetCalendarAsync(_harness.Manager), HttpStatusCode.NotFound, "Bookings.ComplexNotFound");

        static async Task<string> PlacesAsync(HttpClient who) => string.Join(", ",
            (await JsonOf(await who.GetAsync($"{Panel}/workplaces"))).GetProperty("items").EnumerateArray()
                .Select(i => $"{TextOf(i, "id")} {TextOf(i, "myRole")} {i.GetProperty("fields").GetArrayLength()}"));
    }

    /// <summary>Every call of the panel: 404 for strangers as if nothing were there, 403 for a role that is not enough.</summary>
    [Fact]
    public async Task Strangers_scanners_and_managers_should_get_only_what_is_theirs()
    {
        var start = _harness.Tomorrow;
        var match = await _harness.Matches.MatchAsync(start: start, field: _harness.Field);
        var own = (await _harness.OwnAsync(start.AddHours(2)))[0];
        var closing = await _harness.ClosedAsync(start.AddHours(4), start.AddHours(5));
        var before = await SnapshotAsync();

        (string Name, string NotFound, bool ForManagers, Func<HttpClient, Task<HttpResponseMessage>> Call)[] calls =
        [
            ("calendar", "ComplexNotFound", true, c => _harness.GetCalendarAsync(c)),
            ("numbers", "ComplexNotFound", true, c => c.GetAsync($"{Panel}/complexes/{_harness.Complex.Id}/numbers")),
            ("booking", "BookingNotFound", true, c => c.GetAsync($"{Panel}/bookings/{match.BookingId}")),
            ("own booking", "BookingNotFound", true, c => c.GetAsync($"{Panel}/bookings/{own}")),
            ("check own", "FieldNotFound", true, c => _harness.CheckOwnAsync(c, start)),
            ("create own", "FieldNotFound", true, c => _harness.PostOwnAsync(c, start.AddHours(6))),
            ("cancel own", "BookingNotFound", true, c => CancelOwnAsync(c, own)),
            ("cancel", "BookingNotFound", false, c => CancelAsync(c, match.BookingId)),
            ("check closing", "FieldNotFound", false, c => _harness.CheckClosingAsync(c, start, start.AddHours(1))),
            ("close", "FieldNotFound", false, c => _harness.PostClosingAsync(c, start.AddHours(8), start.AddHours(9))),
            ("undo", "ClosingNotFound", false, c => _harness.UndoAsync(c, closing)),
        ];
        foreach (var (name, notFound, forManagers, call) in calls)
        {
            (await CodeOf(await call(_harness.Stranger))).ShouldBe($"Bookings.{notFound}", name);
            (await CodeOf(await call(_harness.StrangeManager))).ShouldBe($"Bookings.{notFound}", name);
            (await CodeOf(await call(_harness.Scanner))).ShouldBe("Bookings.OwnerOnly", name);
            if (!forManagers)
            {
                (await CodeOf(await call(_harness.Manager))).ShouldBe("Bookings.OwnerOnly", name);
            }

            foreach (var role in new[] { Roles.Player, Roles.Admin, Roles.CompanyHr })
            {
                (await call(_harness.Matches.Api.ClientFor(_harness.Complex.OwnerId, role))).StatusCode
                    .ShouldBe(HttpStatusCode.Forbidden, $"{name} {role}");
            }
        }

        (await SnapshotAsync()).ShouldBe(before);
        foreach (var (name, _, _, call) in calls.Where(c => c.ForManagers))
        {
            (await call(_harness.Manager)).IsSuccessStatusCode.ShouldBeTrue(name);
        }

        (await CancelAsync(_harness.Owner, match.BookingId)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        async Task<string> SnapshotAsync() =>
            $"{await _harness.StatusAsync(match.BookingId)} {await _harness.StatusAsync(own)} "
            + $"{await _harness.CountAsync("bookings.bookings")} {await _harness.CountAsync("bookings.actions")} "
            + $"{await _harness.CountAsync("bookings.closings WHERE undone_at IS NULL")}";
    }

    // ---- the calendar ----

    [Fact]
    public async Task A_day_should_show_every_state()
    {
        var noon = _harness.Tomorrow;
        var held = await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), noon, _harness.Field);
        var gathering = await _harness.Matches.MatchAsync(start: noon.AddHours(1), field: _harness.Field);
        var full = await _harness.Matches.MatchAsync(start: noon.AddHours(2), field: _harness.Field);
        await _harness.Matches.FillAsync(full);
        await _harness.OwnAsync(noon.AddHours(3), weeks: 2);
        await _harness.ClosedAsync(noon.AddHours(2), noon.AddHours(6));
        await _harness.OwnAsync(noon.AddHours(13), field: _harness.SecondField);   // 01:00 in the night

        var entries = await _harness.EntriesAsync(noon);

        (await _harness.StatesAsync(noon)).ShouldBe(
            "12:00-13:00 Held, 13:00-14:00 Gathering, 14:00-15:00 Confirmed, 15:00-16:00 Own, 16:00-18:00 Closed");
        (await _harness.StatesAsync(noon, _harness.SecondField)).ShouldBe("01:00-02:00 Own");
        (await _harness.StatesAsync(noon.AddDays(1), _harness.SecondField)).ShouldBe(string.Empty);

        entries[0].GetProperty("bookingId").GetGuid().ShouldBe(held);
        entries[0].GetProperty("holdExpiresAt").GetDateTimeOffset().ShouldBe(_harness.Now.AddMinutes(10));
        entries[0].GetProperty("match").ValueKind.ShouldBe(JsonValueKind.Null);
        entries[1].GetProperty("holdExpiresAt").ValueKind.ShouldBe(JsonValueKind.Null);
        entries[1].GetProperty("priceMinor").GetInt64().ShouldBe(6000);
        var match = entries[1].GetProperty("match");
        (TextOf(match, "captainName"), TextOf(match, "takenSeats"), TextOf(match, "capacity")).ShouldBe((gathering.Captain.Name, "1", "10"));
        TextOf(entries[2].GetProperty("match"), "takenSeats").ShouldBe("10");
        (TextOf(entries[3].GetProperty("own"), "customerName"), entries[3].GetProperty("own").GetProperty("isRepeated").GetBoolean())
            .ShouldBe(("Rauf Həsənov", true));
        (TextOf(entries[4].GetProperty("closing"), "reason"), TextOf(entries[4].GetProperty("closing"), "comment"))
            .ShouldBe(("Repair", "Torun dəyişdirilməsi"));
        entries[4].GetProperty("bookingId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task What_is_not_true_any_more_should_be_free_before_a_timer_or_an_event_says_so()
    {
        var noon = _harness.Tomorrow;
        await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), noon, _harness.Field);
        var match = await _harness.Matches.MatchAsync(start: noon.AddHours(1), field: _harness.Field);
        (await _harness.StatesAsync(noon)).ShouldBe("12:00-13:00 Held, 13:00-14:00 Gathering");

        await _harness.Matches.ExecuteAsync(
            $"UPDATE matches.matches SET status = 'Cancelled', cancel_reason = 'ByCaptain' WHERE id = '{match.Id}'");
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(10));

        (await _harness.StatesAsync(noon)).ShouldBe(string.Empty);
        TextOf(await BookingAsync(_harness.Owner, match.BookingId), "status").ShouldBe("Cancelled");
    }

    [Fact]
    public async Task A_week_should_be_from_monday_and_the_night_should_belong_to_the_evening_before()
    {
        var calendar = await JsonOf(await _harness.GetCalendarAsync(_harness.Owner, "?view=Week"));
        var days = calendar.GetProperty("fields")[0].GetProperty("days").EnumerateArray().ToList();

        days.Count.ShouldBe(7);
        DateOnly.Parse(TextOf(calendar, "from")).DayOfWeek.ShouldBe(DayOfWeek.Monday);
        days.Select(d => TextOf(d, "date")).ShouldContain(DateOf(_harness.Now));
        (TimeOf(days[0], "opensAt"), TimeOf(days[0], "closesAt")).ShouldBe(("10:00", "02:00"));

        _harness.Matches.Clock.Advance(TimeSpan.FromHours(13.5));   // 01:30
        TextOf(await JsonOf(await _harness.GetCalendarAsync(_harness.Owner)), "from").ShouldBe(DateOf(_harness.Now.AddDays(-1)));
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(0.5));
        TextOf(await JsonOf(await _harness.GetCalendarAsync(_harness.Owner)), "from").ShouldBe(DateOf(_harness.Now));

        foreach (var query in new[] { "?date=2031-02-30", "?date=01.02.2031", "?date=0001-01-01", "?date=9999-12-31", "?view=Month", "?view=week" })
        {
            (await _harness.GetCalendarAsync(_harness.Owner, query)).StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
        }
    }

    [Fact]
    public async Task Hours_without_a_price_should_be_told_apart_from_closed_ones()
    {
        await _harness.Matches.ExecuteAsync($"UPDATE fields.hour_prices SET from_minute = 720 WHERE field_id = '{_harness.Field}'");

        var fields = (await JsonOf(await _harness.GetCalendarAsync(_harness.Owner))).GetProperty("fields");

        var hole = fields[0].GetProperty("days")[0].GetProperty("notForSale").EnumerateArray().ShouldHaveSingleItem();
        (TimeOf(hole, "startsAt"), TimeOf(hole, "endsAt")).ShouldBe(("10:00", "12:00"));
        fields[1].GetProperty("days")[0].GetProperty("notForSale").GetArrayLength().ShouldBe(0);
    }

    // ---- the numbers ----

    [Fact]
    public async Task The_numbers_should_compare_today_with_yesterday_at_the_same_time()
    {
        // 2 fields of 16 hours: 32 hours for sale on a day. Tomorrow becomes today.
        var day = _harness.Tomorrow;
        await _harness.OwnAsync(_harness.Now.AddHours(2));                                                 // yesterday, made before noon
        await _harness.Matches.MatchAsync(start: day.AddHours(6), field: _harness.Field);
        await _harness.OwnAsync(day.AddHours(8), field: _harness.SecondField);
        await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), day.AddHours(3), _harness.Field);
        var cancelled = (await _harness.OwnAsync(day.AddHours(4)))[0];
        (await CancelOwnAsync(_harness.Owner, cancelled)).EnsureSuccessStatusCode();
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(1));
        await _harness.OwnAsync(_harness.Now.AddHours(3));                                                 // yesterday, but made later than noon
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(23));
        await _harness.ClosedAsync(day.AddHours(1), day.AddHours(3), "Keep");

        var numbers = await JsonOf(await _harness.Manager.GetAsync($"{Panel}/complexes/{_harness.Complex.Id}/numbers"));

        TextOf(numbers, "date").ShouldBe(DateOf(day));
        numbers.GetProperty("bookings").ToString().ShouldBe("""{"value":2,"before":1}""");
        // 2 hours of 30, because two are closed, and 1 of 32.
        numbers.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":7,"before":3}""");
        numbers.GetProperty("expectedIncomeMinor").GetInt64().ShouldBe(6000 + 5500);
        TextOf(numbers.GetProperty("noShows"), "value").ShouldBe("0");
        DateOnly.Parse(TextOf(numbers.GetProperty("noShows"), "since")).DayOfWeek.ShouldBe(DayOfWeek.Monday);
    }

    [Fact]
    public async Task A_day_without_prices_should_have_no_occupancy()
    {
        await _harness.Matches.ExecuteAsync($"DELETE FROM fields.hour_prices WHERE field_id IN ('{_harness.Field}', '{_harness.SecondField}')");

        (await JsonOf(await _harness.Owner.GetAsync($"{Panel}/complexes/{_harness.Complex.Id}/numbers")))
            .GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":null,"before":null}""");
    }

    // ---- one booking ----

    [Fact]
    public async Task A_match_should_come_with_its_players_and_a_masked_phone()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var (_, phone) = await _harness.UserAsync(match.Captain.Id);
        var friend = (await _harness.Matches.FillAsync(match, upTo: 2))[0];

        var booking = await BookingAsync(_harness.Manager, match.BookingId);

        (TextOf(booking, "kind"), TextOf(booking, "status"), booking.GetProperty("canCancel").GetBoolean()).ShouldBe(("Match", "Confirmed", false));
        booking.GetProperty("number").GetInt64().ShouldBeGreaterThan(80_000);
        TextOf(booking.GetProperty("field"), "name").ShouldBe("Meydança №1");
        var captain = booking.GetProperty("match").GetProperty("captain");
        TextOf(captain, "phone").ShouldBe($"+994 {phone[4..6]} ••• •• {phone[^2..]}");
        booking.ToString().ShouldNotContain(phone[^7..]);
        booking.GetProperty("match").GetProperty("players").EnumerateArray()
            .Select(p => $"{TextOf(p, "name")} {TextOf(p, "isCaptain")}").ShouldBe([$"{match.Captain.Name} True", $"{friend.Name} False"]);
        (await BookingAsync(_harness.Owner, match.BookingId)).GetProperty("canCancel").GetBoolean().ShouldBeTrue();

        _harness.Matches.Clock.SetUtcNow(match.Start);
        (await BookingAsync(_harness.Owner, match.BookingId)).GetProperty("canCancel").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_hold_should_not_tell_who_holds_it()
    {
        var player = await _harness.Matches.PlayerAsync();
        var hold = await _harness.Matches.HoldAsync(player, _harness.Tomorrow, _harness.Field);

        var booking = await BookingAsync(_harness.Owner, hold);

        (TextOf(booking, "kind"), TextOf(booking, "status"), booking.GetProperty("match").ValueKind).ShouldBe(("Match", "Held", JsonValueKind.Null));
        booking.ToString().ShouldNotContain(player.Id.ToString());
        booking.ToString().ShouldNotContain(player.Name);

        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(10));
        booking = await BookingAsync(_harness.Owner, hold);
        (TextOf(booking, "status"), booking.GetProperty("canCancel").GetBoolean(), booking.GetProperty("holdExpiresAt").ValueKind)
            .ShouldBe(("Expired", false, JsonValueKind.Null));
    }
}
