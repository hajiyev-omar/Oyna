using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Matches;
using Matches.Contracts;
using Shouldly;
using static IntegrationTests.Access.AccessHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Access;

/// <summary>Tickets and the two steps at the gate: M-25, M-25b, S-00 to S-04b.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ScannerTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly AccessHarness _harness = new(postgres);
    private TestStaff _staff = null!;

    private DateTimeOffset Now => _harness.Matches.Now;

    public async Task InitializeAsync()
    {
        await _harness.InitializeAsync();
        _staff = await _harness.StaffAsync();
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- the way in ----

    [Fact]
    public async Task A_player_should_be_in_only_after_staff_confirm()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        var early = await TicketViewAsync(player, match);
        (early.GetProperty("opensAt").GetDateTimeOffset(), early.GetProperty("validUntil").GetDateTimeOffset())
            .ShouldBe((match.Start.AddMinutes(-30), match.Start.AddHours(1)));
        _harness.OpenEntry(match);

        var scanned = await _harness.ScanAsync(_staff, player, match);

        scanned.StatusCode.ShouldBe(HttpStatusCode.Created);
        var seen = await JsonOf(scanned);
        (TextOf(seen.GetProperty("player"), "name"), TextOf(seen.GetProperty("player"), "hasPhoto"), TextOf(seen, "fieldName"))
            .ShouldBe((player.Name, "True", "Meydança №1"));
        (await _harness.EntriesAsync(match, player)).ShouldBe(0);
        (await TicketViewAsync(player, match)).GetProperty("enteredAt").ValueKind.ShouldBe(JsonValueKind.Null);

        var id = seen.GetProperty("checkInId").GetGuid();
        var entry = await JsonOf(await DecideAsync(_staff, id));
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(10));
        (await JsonOf(await DecideAsync(_staff, id))).GetRawText().ShouldBe(entry.GetRawText(), "a repeat");

        (await _harness.EntriesAsync(match, player)).ShouldBe(1);
        var ticket = await TicketViewAsync(player, match);
        ticket.GetProperty("enteredAt").GetDateTimeOffset().ShouldBe(entry.GetProperty("enteredAt").GetDateTimeOffset());
        ticket.GetProperty("code").ValueKind.ShouldBe(JsonValueKind.Object, "staff need the QR when the player comes back");
        var member = (await JsonOf(await _harness.Owner.GetAsync("/api/v1/owner/staff"))).GetProperty("items")[0];
        (member.GetProperty("scansThisMonth").GetInt32(), member.GetProperty("lastActiveAt").ValueKind).ShouldBe((1, JsonValueKind.String));
    }

    [Fact]
    public async Task Digits_typed_by_hand_should_find_the_player()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        _harness.OpenEntry(match);
        var code = (await TicketAsync(player, match)).CodeAt(Now);

        var seen = await JsonOf(await _harness.ScanAsync(_staff, $"{code[..4]} {code[4..]}"));

        seen.GetProperty("player").GetProperty("id").GetGuid().ShouldBe(player.Id);
        (await CodeOf(await _harness.ScanAsync(await _harness.StrangerAsync(), code))).ShouldBe("Access.NotYourComplex");
    }

    // ---- S-03 ----

    [Fact]
    public async Task A_code_that_is_not_ours_should_be_invalid_and_a_screenshot_should_be_old()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var ticket = await TicketAsync(match.Captain, match);
        var wrong = ticket.CodeAt(Now.AddHours(1));

        foreach (var code in new[] { "https://oyna.az", wrong, $"OYNA1.{Guid.NewGuid()}.{wrong}" })
        {
            await ShouldFailAsync(await _harness.ScanAsync(_staff, code), HttpStatusCode.Conflict, "Access.CodeInvalid");
        }

        (await CodeOf(await _harness.ScanAsync(_staff, string.Empty))).ShouldBe("Validation.Code");
        await ShouldFailAsync(await _harness.ScanAsync(_staff, $"OYNA1.{ticket.Id}.{wrong}"), HttpStatusCode.Conflict, "Access.CodeExpired");
        await ShouldFailAsync(
            await _harness.ScanAsync(_staff, ticket.QrAt(Now.AddSeconds(-30))), HttpStatusCode.Conflict, "Access.CodeExpired");
        (await _harness.ScanAsync(_staff, ticket.QrAt(Now.AddSeconds(-15)))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await _harness.ScanAsync(_staff, ticket.QrAt(Now.AddSeconds(15)))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Another_complex_should_hear_nothing_about_the_player()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var stranger = await _harness.StrangerAsync();
        var theirs = (await JsonOf(await stranger.Http.GetAsync($"{Scanner}/complexes"))).GetProperty("items")[0].GetProperty("id").GetGuid();

        var refused = await _harness.ScanAsync(stranger, (await TicketAsync(match.Captain, match)).QrAt(Now), complexId: theirs);

        await ShouldFailAsync(refused, HttpStatusCode.Conflict, "Access.WrongComplex");
        (await refused.Content.ReadAsStringAsync()).ShouldNotContain(match.Captain.Name);
    }

    [Fact]
    public async Task The_time_should_have_its_own_codes()
    {
        var match = await _harness.MatchAsync();
        var ticket = await TicketAsync(match.Captain, match);

        (await At(match.Start.AddDays(-2))).GetProperty("startsAt").GetDateTimeOffset().ShouldBe(match.Start);
        (await At(match.Start.AddMinutes(-31))).GetProperty("opensAt").GetDateTimeOffset().ShouldBe(match.Start.AddMinutes(-30));
        (await At(match.Start.AddMinutes(-30))).GetProperty("status").GetInt32().ShouldBe(0);
        var over = await At(match.Start.AddHours(1));

        TextOf(over, "code").ShouldBe("Access.MatchOver");
        TextOf(over.GetProperty("player"), "name").ShouldBe(match.Captain.Name);

        async Task<JsonElement> At(DateTimeOffset now)
        {
            _harness.Matches.Clock.SetUtcNow(now);
            var answer = await _harness.ScanAsync(_staff, ticket.QrAt(now));
            return answer.IsSuccessStatusCode
                ? JsonSerializer.SerializeToElement(new { status = 0 })
                : await answer.Content.ReadFromJsonAsync<JsonElement>();
        }
    }

    [Fact]
    public async Task A_player_who_left_should_not_get_in_even_before_the_event_arrives()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        _harness.OpenEntry(match);
        var ticket = await TicketAsync(player, match);
        var checkIn = await _harness.ScannedAsync(_staff, player, match);
        await JsonOf(await LeaveAsync(player, match));

        await ShouldFailAsync(await DecideAsync(_staff, checkIn), HttpStatusCode.Conflict, "Access.TicketRevoked");
        var view = await TicketViewAsync(player, match, "Revoked");
        (TextOf(view.GetProperty("revoked"), "reason"), view.GetProperty("code").ValueKind).ShouldBe(("Left", JsonValueKind.Null));
        await ShouldFailAsync(await _harness.ScanAsync(_staff, ticket.QrAt(Now)), HttpStatusCode.Conflict, "Access.TicketRevoked");
        await _harness.Matches.ExecuteAsync(
            $"UPDATE access.tickets SET status = 'Issued', revoked_at = NULL, revoke_reason = NULL WHERE id = '{ticket.Id}'");
        await ShouldFailAsync(await _harness.ScanAsync(_staff, ticket.QrAt(Now)), HttpStatusCode.Conflict, "Access.TicketRevoked");
        await ShouldFailAsync(await ByHandAsync(_staff, player, match), HttpStatusCode.Conflict, "Access.TicketRevoked");
    }

    [Fact]
    public async Task A_player_who_came_back_should_get_a_new_ticket()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        var old = await TicketAsync(player, match);
        await JsonOf(await LeaveAsync(player, match));
        await TicketViewAsync(player, match, "Revoked");
        await JsonOf(await JoinAsync(player, match));

        var ticket = await TicketAsync(player, match);
        _harness.OpenEntry(match);

        ticket.Id.ShouldNotBe(old.Id);
        await ShouldFailAsync(await _harness.ScanAsync(_staff, old.QrAt(Now)), HttpStatusCode.Conflict, "Access.TicketRevoked");
        (await _harness.ScanAsync(_staff, ticket.QrAt(Now))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_cancelled_match_should_say_so()
    {
        var match = await _harness.MatchAsync();
        var ticket = await TicketAsync(match.Captain, match);
        _harness.OpenEntry(match);
        await CancelAsync(match.Captain, match);
        await TicketViewAsync(match.Captain, match, "Revoked");

        await ShouldFailAsync(await _harness.ScanAsync(_staff, ticket.QrAt(Now)), HttpStatusCode.Conflict, "Access.MatchCancelled");
        await ShouldFailAsync(await ByHandAsync(_staff, match.Captain, match), HttpStatusCode.Conflict, "Access.MatchCancelled");
    }

    [Fact]
    public async Task Staff_should_not_let_themselves_in()
    {
        var match = await _harness.MatchAsync();
        var captain = await _harness.StaffAsync("Manager", who: match.Captain);
        _harness.OpenEntry(match);

        await ShouldFailAsync(await _harness.ScanAsync(captain, match.Captain, match), HttpStatusCode.Conflict, "Access.OwnEntry");
        await ShouldFailAsync(await ByHandAsync(captain, match.Captain, match), HttpStatusCode.Conflict, "Access.OwnEntry");
        var checkIn = await _harness.ScannedAsync(_staff, match.Captain, match);
        await ShouldFailAsync(await DecideAsync(captain, checkIn), HttpStatusCode.Conflict, "Access.OwnEntry");
        await JsonOf(await DecideAsync(_staff, checkIn));
    }

    // ---- used, again ----

    [Fact]
    public async Task A_used_ticket_should_let_the_player_in_again_only_with_a_line_in_the_log()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, match.Captain, match);
        var enteredAt = Now;
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(20));

        var refused = await _harness.ScanAsync(_staff, match.Captain, match);

        var details = await refused.Content.ReadFromJsonAsync<JsonElement>();
        (refused.StatusCode, TextOf(details, "code")).ShouldBe((HttpStatusCode.Conflict, "Access.TicketUsed"));
        (details.GetProperty("enteredAt").GetDateTimeOffset(), TextOf(details, "fieldName"), TextOf(details.GetProperty("player"), "name"))
            .ShouldBe((enteredAt, "Meydança №1", match.Captain.Name));
        var again = details.GetProperty("checkInId").GetGuid();
        (await CodeOf(await DecideAsync(_staff, again))).ShouldBe("Access.TicketUsed", "confirm is not enough");
        await JsonOf(await DecideAsync(_staff, again, "readmit"));
        await JsonOf(await DecideAsync(_staff, again, "readmit"));

        (await _harness.EntriesAsync(match, match.Captain)).ShouldBe(1);
        (await _harness.EntriesAsync(match, match.Captain, repeats: true)).ShouldBe(1);
        (await TicketViewAsync(match.Captain, match)).GetProperty("enteredAt").GetDateTimeOffset().ShouldBe(enteredAt);
    }

    [Fact]
    public async Task A_scan_should_be_decided_once_and_soon()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var rejected = await _harness.ScannedAsync(_staff, match.Captain, match);
        (await DecideAsync(_staff, rejected, "reject")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DecideAsync(_staff, rejected, "reject")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldFailAsync(await DecideAsync(_staff, rejected), HttpStatusCode.Conflict, "Access.AlreadyDecided");

        var old = await _harness.ScannedAsync(_staff, match.Captain, match);
        await ShouldFailAsync(await DecideAsync(_staff, old, "readmit"), HttpStatusCode.Conflict, "Access.NotEnteredYet");
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        await ShouldFailAsync(await DecideAsync(_staff, old), HttpStatusCode.Conflict, "Access.ScanExpired");

        var good = await _harness.ScannedAsync(_staff, match.Captain, match);
        await JsonOf(await DecideAsync(_staff, good));
        await ShouldFailAsync(await DecideAsync(_staff, good, "reject"), HttpStatusCode.Conflict, "Access.AlreadyDecided");
        await ShouldFailAsync(await DecideAsync(_staff, Guid.NewGuid()), HttpStatusCode.NotFound, "Access.CheckInNotFound");
    }

    [Fact]
    public async Task A_repeated_scan_should_get_the_first_answer_also_when_its_code_is_old()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        _harness.OpenEntry(match);
        var requestId = Guid.NewGuid();
        var qr = (await TicketAsync(player, match)).QrAt(Now);

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _harness.ScanAsync(_staff, qr, requestId)));
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(1));
        var late = await _harness.ScanAsync(_staff, qr, requestId);

        answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        late.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ids = await Task.WhenAll(answers.Append(late).Select(async a => TextOf(await JsonOf(a), "checkInId")));
        ids.Distinct().ShouldHaveSingleItem();
        var other = (await TicketAsync(match.Captain, match)).QrAt(Now);
        await ShouldFailAsync(await _harness.ScanAsync(_staff, other, requestId), HttpStatusCode.Conflict, "Access.RequestIdReused");
    }

    // ---- by hand ----

    [Fact]
    public async Task By_hand_should_need_a_place_a_photo_and_a_reason()
    {
        var player = await _harness.PlayerAsync();
        var faceless = await _harness.PlayerAsync(hasPhoto: false);
        var match = await _harness.MatchAsync(player);
        await JsonOf(await JoinAsync(faceless, match));
        var stranger = await _harness.PlayerAsync();
        await ShouldFailAsync(await ByHandAsync(_staff, player, match), HttpStatusCode.Conflict, "Access.WrongDay");
        _harness.OpenEntry(match);

        await ShouldFailAsync(await ByHandAsync(_staff, stranger, match), HttpStatusCode.NotFound, "Access.PlayerNotInMatch");
        await ShouldFailAsync(await ByHandAsync(_staff, faceless, match), HttpStatusCode.Conflict, "Access.PhotoMissing");
        TextOf(await TicketViewAsync(faceless, match, "NoPhoto"), "code").ShouldBeEmpty();
        (await CodeOf(await ByHandAsync(_staff, player, match, "Friend"))).ShouldBe("Validation.Reason");
        (await CodeOf(await ByHandAsync(_staff, player, match, "Other"))).ShouldBe("Validation.Comment");
        (await CodeOf(await ByHandAsync(_staff, player, match, "Other", "abcd"))).ShouldBe("Validation.Comment");
        (await CodeOf(await ByHandAsync(_staff, player, match, "Other", new string('a', 301)))).ShouldBe("Validation.Comment");
        (await _harness.EntriesAsync(match, player)).ShouldBe(0);

        var requestId = Guid.NewGuid();
        var first = await ByHandAsync(_staff, player, match, "Other", "Lost the phone", requestId);
        var second = await ByHandAsync(_staff, player, match, "Other", "Lost the phone", requestId);

        (first.StatusCode, second.StatusCode).ShouldBe((HttpStatusCode.Created, HttpStatusCode.OK));
        (await JsonOf(second)).GetRawText().ShouldBe((await JsonOf(first)).GetRawText());
        await ShouldFailAsync(
            await ByHandAsync(_staff, player, match, requestId: requestId), HttpStatusCode.Conflict, "Access.RequestIdReused");
        await ShouldFailAsync(await ByHandAsync(_staff, player, match), HttpStatusCode.Conflict, "Access.TicketUsed");
        (await _harness.EntriesAsync(match, player)).ShouldBe(1);
        (await _harness.Matches.ScalarAsync<string>(
            $"SELECT method || ':' || manual_reason || ':' || comment FROM access.check_ins WHERE match_id = '{match.Id}' AND status = 'Confirmed'"))
            .ShouldBe("Manual:Other:Lost the phone");
    }

    // ---- who may do it ----

    [Fact]
    public async Task Staff_of_another_complex_should_see_and_do_nothing()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var checkIn = await _harness.ScannedAsync(_staff, match.Captain, match);
        var stranger = await _harness.StrangerAsync();

        foreach (var decision in new[] { "confirm", "reject", "readmit" })
        {
            await ShouldFailAsync(await DecideAsync(stranger, checkIn, decision), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        }

        await ShouldFailAsync(await _harness.DayAsync(stranger), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        await ShouldFailAsync(await _harness.DayAsync(stranger, "offline-list"), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        await ShouldFailAsync(await ByHandAsync(stranger, match.Captain, match), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        await ShouldFailAsync(
            await stranger.Http.GetAsync($"{Scanner}/matches/{match.Id}/players/{match.Captain.Id}/photo"),
            HttpStatusCode.NotFound, "Access.PhotoNotFound");
        await JsonOf(await DecideAsync(_staff, checkIn));
    }

    [Fact]
    public async Task A_removed_person_should_be_out_at_once_with_the_same_token()
    {
        var match = await _harness.MatchAsync();
        _harness.OpenEntry(match);
        var checkIn = await _harness.ScannedAsync(_staff, match.Captain, match);

        await _harness.RemoveStaffAsync(_staff);

        await ShouldFailAsync(await DecideAsync(_staff, checkIn), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        await ShouldFailAsync(await _harness.DayAsync(_staff), HttpStatusCode.Forbidden, "Access.NotYourComplex");
        (await JsonOf(await _staff.Http.GetAsync($"{Scanner}/complexes"))).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await _harness.EntriesAsync(match, match.Captain)).ShouldBe(0);
    }

    [Fact]
    public async Task The_role_should_be_needed_on_every_route()
    {
        var match = await _harness.MatchAsync();
        var player = match.Captain.Http;
        var body = new { requestId = Guid.NewGuid(), complexId = _harness.Complex.Id, code = "12345678" };

        (await player.GetAsync($"{Scanner}/complexes")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.GetAsync($"{Scanner}/complexes/{_harness.Complex.Id}/matches")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.GetAsync($"{Scanner}/complexes/{_harness.Complex.Id}/offline-list")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.GetAsync($"{Scanner}/matches/{match.Id}/players/{match.Captain.Id}/photo")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.PostAsJsonAsync($"{Scanner}/scans", body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.PostAsJsonAsync($"{Scanner}/manual-entries", body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await player.PostAsync($"{Scanner}/check-ins/{Guid.NewGuid()}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _harness.Matches.Api.ClientFor(null).GetAsync($"{Scanner}/complexes")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldFailAsync(
            await GetTicketAsync(await _harness.PlayerAsync(), match), HttpStatusCode.NotFound, "Access.TicketNotFound");
        await ShouldFailAsync(
            await GetTicketAsync(match.Captain, match with { Id = Guid.NewGuid() }), HttpStatusCode.NotFound, "Access.TicketNotFound");
    }

    /// <summary>The number is only for the first time: afterwards it may belong to somebody else.</summary>
    [Fact]
    public async Task A_new_owner_of_the_number_should_not_become_staff()
    {
        await JsonOf(await _harness.DayAsync(_staff));
        await _harness.Matches.ExecuteAsync($"UPDATE identity.users SET phone = '{TestSecrets.NewPhone()}' WHERE id = '{_staff.UserId}'");
        var newcomer = Guid.NewGuid();
        await _harness.Matches.ExecuteAsync(
            $"INSERT INTO identity.users (id, phone, status, created_at, session_version) VALUES ('{newcomer}', '{_staff.Phone}', 'Active', now(), 1)");

        await JsonOf(await _harness.DayAsync(_staff));
        await ShouldFailAsync(
            await _harness.DayAsync(_staff with { Http = _harness.Matches.Api.ClientFor(newcomer, Roles.Staff) }),
            HttpStatusCode.Forbidden, "Access.NotYourComplex");
    }

    // ---- the day ----

    [Fact]
    public async Task The_day_should_show_its_matches_with_the_players_and_only_the_offline_list_their_tickets()
    {
        var player = await _harness.PlayerAsync();
        var evening = new DateTimeOffset(Now.Date.AddDays(5), TimeSpan.Zero).AddHours(17);   // 21:00 in Baku
        var match = await _harness.MatchAtAsync(evening, player);
        var night = await _harness.MatchAtAsync(evening.AddHours(4));      // 01:00: still the same working day
        await _harness.MatchAtAsync(evening.AddHours(14));                 // 11:00 of the next one
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, player, match);

        var day = await JsonOf(await _harness.DayAsync(_staff));

        var matches = day.GetProperty("matches").EnumerateArray().ToList();
        matches.Select(m => m.GetProperty("id").GetGuid()).ShouldBe([match.Id, night.Id]);
        (TextOf(day, "date"), TextOf(matches[0], "takenSeats"), TextOf(matches[0], "entered"), TextOf(matches[0], "captainName"))
            .ShouldBe((evening.ToString("yyyy-MM-dd"), "2", "1", match.Captain.Name));
        matches.SelectMany(m => m.GetProperty("players").EnumerateArray()).ShouldAllBe(p => p.GetProperty("ticket").ValueKind == JsonValueKind.Null);

        var offline = (await JsonOf(await _harness.DayAsync(_staff, "offline-list"))).GetProperty("matches")[0].GetProperty("players");
        var mine = offline.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == player.Id).GetProperty("ticket");
        new PhoneTicket(mine.GetProperty("id").GetGuid(), TextOf(mine, "secret")).ShouldBe(await TicketAsync(player, match));
        var complex = (await JsonOf(await _staff.Http.GetAsync($"{Scanner}/complexes"))).GetProperty("items").EnumerateArray().Single();
        (TextOf(complex, "name"), TextOf(complex, "role"), TextOf(complex, "fieldCount"), TextOf(complex, "matchesToday"))
            .ShouldBe(("Yasamal Arena", "Scanner", "1", "2"));
    }

    // ---- events ----

    [Fact]
    public async Task A_seat_given_up_before_its_ticket_was_made_should_never_get_a_good_one()
    {
        var match = await _harness.MatchAsync();
        var player = await _harness.PlayerAsync();
        var seat = Guid.NewGuid();
        var taken = new SeatTakenV1(
            Guid.NewGuid(), Now, 2, seat, match.Id, match.BookingId, player.Id, "Join", match.FieldId, match.Start, match.Start.AddHours(1),
            match.Start.AddMinutes(-30));
        var released = new SeatReleasedV1(
            Guid.NewGuid(), Now, 3, seat, match.Id, match.BookingId, player.Id, "Removed", match.FieldId, match.Start,
            match.Start.AddHours(1), match.Start.AddMinutes(-30));

        await _harness.Matches.SendAsync(released);
        await _harness.Matches.SendAsync(taken);
        await _harness.Matches.SendAsync(released with { Reason = "Cancelled" });

        (await _harness.Matches.ScalarAsync<string>($"SELECT string_agg(status || ':' || revoke_reason, ',') FROM access.tickets WHERE seat_id = '{seat}'"))
            .ShouldBe("Revoked:Removed");
    }

    // ---- who has entered stays ----

    [Fact]
    public async Task A_player_on_the_field_should_not_leave_or_be_removed()
    {
        var player = await _harness.PlayerAsync();
        var match = await _harness.MatchAsync(player);
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, player, match);
        await _harness.EnterAsync(_staff, match.Captain, match);

        await ShouldFailAsync(await LeaveAsync(player, match), HttpStatusCode.Conflict, "Matches.AlreadyEntered");
        await ShouldFailAsync(await RemoveAsync(match.Captain, match, player), HttpStatusCode.Conflict, "Matches.AlreadyEntered");
        await ShouldFailAsync(
            await HandOverAsync(match.Captain, match, player, leave: true), HttpStatusCode.Conflict, "Matches.AlreadyEntered");
        (await HandOverAsync(match.Captain, match, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _harness.Matches.TakenAsync(match)).ShouldBe(2);
    }

    // ---- races ----

    [Fact]
    public async Task Two_scanners_should_let_a_player_in_once_in_10_rounds()
    {
        var other = await _harness.StaffAsync();
        var players = await Task.WhenAll(Enumerable.Range(0, 9).Select(_ => _harness.PlayerAsync()));
        var match = await _harness.MatchAsync(players);
        _harness.OpenEntry(match);

        foreach (var player in players.Append(match.Captain))
        {
            var scans = await Task.WhenAll(_harness.ScannedAsync(_staff, player, match), _harness.ScannedAsync(other, player, match));

            var answers = await Task.WhenAll(
                Task.Run(async () => await CodeOf(await DecideAsync(_staff, scans[0]))),
                Task.Run(async () => await CodeOf(await DecideAsync(other, scans[1]))),
                Task.Run(async () => await CodeOf(await ByHandAsync(other, player, match))));

            answers.Count(a => a is "OK" or "Created").ShouldBe(1, string.Join(',', answers));
            answers.Count(a => a == "Access.TicketUsed").ShouldBe(2, string.Join(',', answers));
            (await _harness.EntriesAsync(match, player)).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Confirm_against_leave_and_remove_should_have_one_winner_in_9_rounds()
    {
        var players = await Task.WhenAll(Enumerable.Range(0, 9).Select(_ => _harness.PlayerAsync()));
        var match = await _harness.MatchAsync(players);
        _harness.OpenEntry(match);

        foreach (var (player, i) in players.Select((p, i) => (p, i)))
        {
            var checkIn = await _harness.ScannedAsync(_staff, player, match);

            var confirm = Task.Run(async () => await CodeOf(await DecideAsync(_staff, checkIn)));
            var leave = Task.Run(async () => await CodeOf(i % 2 == 0 ? await LeaveAsync(player, match) : await RemoveAsync(match.Captain, match, player)));
            var (entered, left) = (await confirm, await leave);

            (entered, left is "OK" or "NoContent" ? "gone" : left).ShouldBeOneOf(("OK", "Matches.AlreadyEntered"), ("Access.TicketRevoked", "gone"));
        }
    }
}
