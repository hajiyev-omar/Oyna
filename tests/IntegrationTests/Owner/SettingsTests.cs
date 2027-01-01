using System.Net;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Fields;
using IntegrationTests.Matches;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-07 and O-08: what applies at once, what waits for an admin (A-03, A-05), and the opening hours.</summary>
[Collection(PostgresCollection.Name)]
public sealed class SettingsTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[100]];

    private readonly OwnerHarness _harness = new(postgres, files.Settings);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync()
    {
        var errors = _harness.Matches.Api.Errors.ToArray();
        await _harness.DisposeAsync();
        errors.ShouldBeEmpty("unexpected exceptions behind a 500");
    }

    // ---- rights ----

    [Fact]
    public async Task Only_the_owner_should_open_and_change_the_settings()
    {
        var (form, change) = (await _harness.FormAsync(("name", "Yeni ad")), await _harness.ChangeAsync(("address", "Yeni küç. 5")));
        var photo = await PhotoAsync();

        foreach (var who in new[] { _harness.Manager, _harness.Scanner, _harness.Admin })
        {
            (await who.GetAsync(_harness.SettingsUrl)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await _harness.PutSettingsAsync(form, who)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await _harness.UploadAsync(Jpeg, who)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await ShouldFailAsync(await _harness.Stranger.GetAsync(_harness.SettingsUrl), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await _harness.PutSettingsAsync(form, _harness.Stranger), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await _harness.UploadAsync(Jpeg, _harness.Stranger), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await _harness.Stranger.GetAsync(PhotoUrl(photo)), HttpStatusCode.NotFound, "Fields.FileNotFound");

        foreach (var who in new[] { _harness.Owner, _harness.Manager })
        {
            (await who.GetAsync(Changes)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await who.GetAsync($"{Changes}/{change}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await _harness.ApproveAsync(change, who)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await _harness.RejectAsync(change, admin: who)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await ShouldFailAsync(await _harness.ApproveAsync(Guid.NewGuid()), HttpStatusCode.NotFound, "Fields.ChangeNotFound");
        await ShouldFailAsync(await _harness.Admin.GetAsync($"{Changes}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "Fields.ChangeNotFound");
    }

    // ---- at once and after an admin ----

    [Fact]
    public async Task Amenities_and_hours_should_apply_at_once_and_the_rest_after_an_approval_everywhere()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var saved = await _harness.SaveAsync(
            ("name", "  Yasamal Park "), ("address", "Yeni küç. 7"), ("latitude", 40.41), ("amenities", new[] { "Cafe", "Parking" }),
            ("hours", Hours("09:00", "24:00", closed: "Sunday")));

        // At once.
        saved.GetProperty("amenities").EnumerateArray().Select(a => a.GetString()).ShouldBe(["Cafe", "Parking"]);
        saved.GetProperty("hours").EnumerateArray().Select(h => $"{TextOf(h, "day")} {TextOf(h, "opensAt")}-{TextOf(h, "closesAt")}")
            .ShouldBe(Week.Take(6).Select(d => $"{d} 09:00-24:00"));
        var card = await PlayersSeeAsync();
        card.GetProperty("field").GetProperty("complex").GetProperty("amenities").GetArrayLength().ShouldBe(2);
        card.GetProperty("week").GetArrayLength().ShouldBe(6);

        // Not yet.
        TextOf(saved.GetProperty("visible"), "name").ShouldBe("Yasamal Arena");
        var waiting = saved.GetProperty("waitingChange");
        TextOf(waiting, "name").ShouldBe("Yasamal Park");
        PartsOf(waiting).ShouldBe(["Name", "Address", "Location"]);
        NameOf(card).ShouldBe("Yasamal Arena");

        var id = waiting.GetProperty("id").GetGuid();
        var item = (await ItemsAsync("Waiting")).Single(i => i.GetProperty("id").GetGuid() == id);
        (TextOf(item, "complexName"), TextOf(item, "companyName"), TextOf(item, "status")).ShouldBe(("Yasamal Arena", "Test MMC", "Waiting"));
        PartsOf(item).ShouldBe(["Name", "Address", "Location"]);
        var change = await JsonOf(await _harness.Admin.GetAsync($"{Changes}/{id}"));
        (TextOf(change.GetProperty("old"), "address"), TextOf(change.GetProperty("new"), "address")).ShouldBe(("Test küç. 1", "Yeni küç. 7"));
        change.GetProperty("ownerId").GetGuid().ShouldBe(_harness.Complex.OwnerId);
        TextOf(await ComplexRowAsync(), "waitingChangeId").ShouldBe(id.ToString());
        (await CardAsync()).GetProperty("waitingChange").GetProperty("id").GetGuid().ShouldBe(id);

        var waitingNow = await WaitingOnDashboardAsync();
        waitingNow.ShouldBe((await JsonOf(await _harness.Admin.GetAsync(Changes))).GetProperty("total").GetInt32());

        (await _harness.ApproveAsync(id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await WaitingOnDashboardAsync()).ShouldBe(waitingNow - 1);

        var after = await _harness.SettingsAsync();
        (TextOf(after.GetProperty("visible"), "name"), after.GetProperty("waitingChange").ValueKind).ShouldBe(("Yasamal Park", JsonValueKind.Null));
        NameOf(await PlayersSeeAsync()).ShouldBe("Yasamal Park");
        TextOf(await ComplexRowAsync(), "waitingChangeId").ShouldBe(string.Empty);
        (await ItemsAsync("Archive")).Single(i => i.GetProperty("id").GetGuid() == id).GetProperty("decidedAt").ValueKind.ShouldBe(JsonValueKind.String);

        // The players of a coming match go to the new address.
        await _harness.UntilAsync(async () => (await ViewAsync(match.Captain, match)).GetRawText().Contains("Yeni küç. 7"), "the match has the old address");
        (await ViewAsync(match.Captain, match)).GetRawText().ShouldContain("Yasamal Park");

        (await _harness.OwnerLogAsync()).ShouldBe("AmenitiesChanged, ChangeSent, HoursChanged");
        (await _harness.Matches.ScalarAsync<string>(
            $"SELECT string_agg(concat_ws(' ', action, change_id), ',') FROM fields.admin_actions WHERE complex_id = '{_harness.Complex.Id}'"))
            .ShouldBe($"ChangeApproved {id}");
        foreach (var sql in new[] { "UPDATE fields.owner_actions SET at = now()", "DELETE FROM fields.owner_actions", "TRUNCATE fields.owner_actions" })
        {
            (await Should.ThrowAsync<PostgresException>(() => _harness.Matches.ExecuteAsync(sql))).SqlState.ShouldBe("23001");
        }
    }

    [Fact]
    public async Task A_match_that_is_over_should_keep_the_name_it_was_played_under()
    {
        var played = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        _harness.Matches.Clock.Advance(TimeSpan.FromDays(2));
        var coming = await _harness.Matches.MatchAsync(start: _harness.Now.AddDays(1), field: _harness.Field);

        await _harness.ApproveAsync(await _harness.ChangeAsync(("name", "Yasamal Park")));

        await _harness.UntilAsync(async () => await NameAsync(coming) == "Yasamal Park", "the coming match has the old name");
        (await NameAsync(played)).ShouldBe("Yasamal Arena");

        Task<string> NameAsync(TestMatch match) => _harness.Matches.ScalarAsync<string>($"SELECT complex_name FROM matches.matches WHERE id = '{match.Id}'");
    }

    [Fact]
    public async Task A_rejection_should_reach_the_owner_and_go_with_the_next_change()
    {
        var id = await _harness.ChangeAsync(("name", "Ən yaxşı arena"));
        (await _harness.RejectAsync(id, " ")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _harness.RejectAsync(id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var settings = await _harness.SettingsAsync();
        settings.GetProperty("waitingChange").ValueKind.ShouldBe(JsonValueKind.Null);
        var rejection = settings.GetProperty("rejection");
        (TextOf(rejection, "reason"), TextOf(rejection, "name")).ShouldBe(("Şəkillər aydın deyil", "Ən yaxşı arena"));
        TextOf((await CardAsync()).GetProperty("rejection"), "reason").ShouldBe("Şəkillər aydın deyil");
        NameOf(await PlayersSeeAsync()).ShouldBe("Yasamal Arena");

        // The same again is a new change.
        var again = await _harness.ChangeAsync(("name", "Ən yaxşı arena"));
        again.ShouldNotBe(id);
        (await _harness.SettingsAsync()).GetProperty("rejection").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Another_save_should_replace_the_waiting_change_and_the_visible_data_should_withdraw_it()
    {
        var first = await _harness.ChangeAsync(("name", "Birinci"));
        var second = await _harness.ChangeAsync(("name", "İkinci"));

        second.ShouldNotBe(first);
        await ShouldFailAsync(await _harness.ApproveAsync(first), HttpStatusCode.Conflict, "Fields.ChangeNotWaiting");
        await ShouldFailAsync(await _harness.RejectAsync(first), HttpStatusCode.Conflict, "Fields.ChangeNotWaiting");
        TextOf(await JsonOf(await _harness.Admin.GetAsync($"{Changes}/{first}")), "status").ShouldBe("Replaced");

        // Saving something else leaves it where it is in the queue.
        (await _harness.SaveAsync(("amenities", new[] { "Cafe" }))).GetProperty("waitingChange").GetProperty("id").GetGuid().ShouldBe(second);

        (await _harness.SaveAsync(("name", "Yasamal Arena"))).GetProperty("waitingChange").ValueKind.ShouldBe(JsonValueKind.Null);
        await ShouldFailAsync(await _harness.ApproveAsync(second), HttpStatusCode.Conflict, "Fields.ChangeNotWaiting");
        (await ItemsAsync("Waiting")).Concat(await ItemsAsync("Archive")).Select(i => i.GetProperty("id").GetGuid())
            .ShouldNotContain(i => i == first || i == second);
        (await _harness.OwnerLogAsync()).ShouldBe("ChangeSent, ChangeSent, AmenitiesChanged, ChangeWithdrawn");
    }

    [Fact]
    public async Task An_old_form_should_not_overwrite_a_newer_one_and_a_repeat_should_change_nothing()
    {
        var (old, mine) = (await _harness.FormAsync(("amenities", new[] { "Stands" })), await _harness.FormAsync(("name", "Yeni"), ("hours", Hours("10:00", "23:00"))));
        var saved = await JsonOf(await _harness.PutSettingsAsync(mine));

        await ShouldFailAsync(await _harness.PutSettingsAsync(old), HttpStatusCode.Conflict, "Fields.SettingsChanged");
        var repeated = await JsonOf(await _harness.PutSettingsAsync(mine));
        TextOf(repeated, "version").ShouldBe(TextOf(saved, "version"));
        (await _harness.OwnerLogAsync()).ShouldBe("ChangeSent, HoursChanged");

        // A decision of an admin counts as a newer form, also a rejection.
        var open = await _harness.FormAsync(("name", "Başqa"));
        await _harness.RejectAsync(saved.GetProperty("waitingChange").GetProperty("id").GetGuid());
        await ShouldFailAsync(await _harness.PutSettingsAsync(open), HttpStatusCode.Conflict, "Fields.SettingsChanged");
    }

    [Fact]
    public async Task A_wrong_form_should_change_nothing()
    {
        (string Part, object? Value, string Code)[] wrong =
        [
            ("name", " ", "Validation.Name"), ("name", new string('a', 101), "Validation.Name"), ("name", "a\0b", "Validation.Name"),
            ("name", null, "Validation.Name"), ("address", null, "Validation.Address"), ("district", new string('a', 61), "Validation.District"),
            ("latitude", 10, "Validation.Latitude"), ("longitude", null, "Validation.Longitude"), ("amenities", new[] { "Pool" }, "Validation.Amenities"),
            ("amenities", new[] { "Cafe", "Cafe" }, "Validation.Amenities"), ("amenities", null, "Validation.Amenities"),
            ("photoIds", null, "Validation.PhotoIds"), ("photoIds", new[] { Guid.NewGuid() }, "Fields.PhotoNotFound"),
            ("hours", null, "Fields.HoursInvalid"), ("hours", Array.Empty<object>(), "Fields.HoursInvalid"), ("hours", new object?[] { null }, "Fields.HoursInvalid"),
            ("hours", Hours("10:15", "22:00"), "Fields.HoursInvalid"), ("hours", Hours("10:00", "07:00"), "Fields.HoursInvalid"),
            ("hours", new[] { Day("Monday", "10:00", "22:00"), Day("Monday", "10:00", "23:00") }, "Fields.HoursInvalid"),
            ("hours", new[] { Day("monday", "10:00", "22:00") }, "Fields.HoursInvalid"),
            ("hours", new[] { Day("Sunday", "10:00", "04:00"), Day("Monday", "03:00", "22:00") }, "Fields.HoursInvalid"),
        ];
        foreach (var (part, value, code) in wrong)
        {
            var response = await _harness.PutSettingsAsync(await _harness.FormAsync((part, value), ("version", 0)));
            (response.StatusCode, await CodeOf(response)).ShouldBe((HttpStatusCode.BadRequest, code), $"{part}: {JsonSerializer.Serialize(value)}");
        }

        TextOf(await _harness.SettingsAsync(), "version").ShouldBe("0");
        (await _harness.SaveAsync(("hours", new[] { Day("Sunday", "10:00", "03:00"), Day("Monday", "03:00", "22:00") })))
            .GetProperty("hours").GetArrayLength().ShouldBe(2);

        static object Day(string day, string opensAt, string closesAt) => new { day, opensAt, closesAt };
    }

    // ---- opening hours ----

    [Fact]
    public async Task Shorter_hours_should_keep_what_is_booked_list_it_and_take_nothing_new()
    {
        var late = _harness.Tomorrow.AddHours(13);   // 01:00 in the night
        var match = await _harness.Matches.MatchAsync(start: late, field: _harness.Field);
        var inside = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var holder = await _harness.Matches.PlayerAsync();
        var hold = await _harness.Matches.HoldAsync(holder, late, _harness.SecondField);
        var own = (await _harness.OwnAsync(_harness.Tomorrow.AddHours(-2))).Single();   // 10:00
        var closing = await _harness.ClosedAsync(_harness.Tomorrow.AddHours(12), late);

        var saved = await _harness.SaveAsync(("hours", Hours("12:00", "24:00")));

        saved.GetProperty("outsideHours").EnumerateArray().Select(b => $"{TextOf(b, "bookingId")} {TextOf(b, "kind")}")
            .ShouldBe([$"{own} Own", $"{match.BookingId} Match", $"{hold} Held"], ignoreOrder: true);
        (await _harness.StatusAsync(match.BookingId)).ShouldBe("Confirmed");
        (await _harness.StatusAsync(own)).ShouldBe("Confirmed");
        (await _harness.StatusAsync(inside.BookingId)).ShouldBe("Confirmed");
        (await _harness.CountAsync($"bookings.closings WHERE id = '{closing}' AND undone_at IS NULL")).ShouldBe(1);

        // The hold that is being filled in becomes a match.
        (await JsonOf(await PostMatchAsync(holder, hold))).GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);

        // The calendar still shows them.
        (await _harness.StatesAsync(_harness.Tomorrow)).ShouldContain("10:00-11:00 Own");

        var player = await _harness.Matches.PlayerAsync();
        (await CodeOf(await _harness.Matches.PostHoldAsync(player, _harness.Field, late.AddDays(1)))).ShouldBe("Bookings.OutsideOpeningHours");
        (await CodeOf(await _harness.PostOwnAsync(_harness.Owner, late.AddDays(1)))).ShouldBe("Bookings.OutsideOpeningHours");
        (await StartsAsync(_harness.Tomorrow.AddDays(1))).ShouldBe(["12:00", "23:00"]);
    }

    /// <summary>The change of the user: shorten, save prices, lengthen.</summary>
    [Fact]
    public async Task Prices_of_hours_that_were_cut_should_come_back_with_the_hours()
    {
        // 10:00 to 02:00 for 60 AZN, the night after midnight for 80.
        await _harness.Owner.GetAsync(_harness.PricesUrl);
        var week = Week.SelectMany(d => new object[]
        {
            new { day = d, from = "10:00", to = "24:00", pricePerHourMinor = 6000 }, new { day = d, from = "00:00", to = "02:00", pricePerHourMinor = 8000 },
        });
        await JsonOf(await PutPricesAsync(week, version: 0));
        var rows = await RowsAsync();

        // Shorter at both ends, and no Sunday at all.
        await _harness.SaveAsync(("hours", Hours("12:00", "24:00", closed: "Sunday")));
        (await RowsAsync()).ShouldBe(rows);   // every price is still stored
        (await _harness.GridAsync()).ShouldBe(Week.Take(6).SelectMany(d => new[] { $"{d} 12:00-17:00 6000", $"{d} 17:00-20:00 6000", $"{d} 20:00-24:00 6000" }));
        (await PricesForPlayersAsync()).ShouldBe("6000-6000");   // the 80 of the night is not for sale
        (await HoldAsync(_harness.Tomorrow.AddHours(-1))).ShouldBe("Bookings.OutsideOpeningHours");

        // The form sends only open hours, all of them 10 AZN more.
        await _harness.SavePricesAsync(p => p + 1000);
        (await _harness.GridAsync()).ShouldAllBe(c => c.EndsWith(" 7000", StringComparison.Ordinal));

        // Nothing has changed in the open hours: no new line in the log.
        await _harness.SavePricesAsync(p => p);
        (await _harness.CountAsync($"fields.price_changes WHERE field_id = '{_harness.Field}'")).ShouldBe(2);

        await _harness.SaveAsync(("hours", Hours("10:00", "02:00")));
        (await _harness.GridAsync()).Where(c => c.StartsWith("Monday", StringComparison.Ordinal)).ShouldBe(
        [
            "Monday 10:00-12:00 6000", "Monday 12:00-17:00 7000", "Monday 17:00-20:00 7000", "Monday 20:00-24:00 7000", "Monday 00:00-02:00 8000",
        ]);
        (await _harness.GridAsync()).Where(c => c.StartsWith("Sunday", StringComparison.Ordinal)).Select(c => c[^4..]).ShouldBe(["6000", "6000", "6000", "6000", "8000"]);
        (await PricesForPlayersAsync()).ShouldBe("6000-8000");

        // And they are for sale again.
        var day = Enumerable.Range(2, 7).Select(d => _harness.Now.AddDays(d)).First(d => d.AddHours(4).DayOfWeek == DayOfWeek.Sunday);   // never tomorrow
        (await HoldAsync(day.AddHours(-1))).ShouldBe("6000");
        (await HoldAsync(day.AddHours(13))).ShouldBe("8000");   // 01:00
        (await HoldAsync(_harness.Tomorrow.AddHours(13))).ShouldBe("8000");

        async Task<string> HoldAsync(DateTimeOffset start)
        {
            var player = await _harness.Matches.PlayerAsync();
            var response = await _harness.Matches.PostHoldAsync(player, _harness.Field, start);
            return response.IsSuccessStatusCode ? TextOf(await JsonOf(response), "priceMinor") : await CodeOf(response);
        }

        async Task<string> PricesForPlayersAsync()
        {
            var card = await PlayersSeeAsync();
            var field = card.GetProperty("field");
            var week = card.GetProperty("week").EnumerateArray().SelectMany(d => d.GetProperty("prices").EnumerateArray())
                .Select(p => p.GetProperty("pricePerHourMinor").GetInt64()).ToList();
            $"{week.Min()}-{week.Max()}".ShouldBe($"{TextOf(field, "priceFromMinor")}-{TextOf(field, "priceToMinor")}");
            return $"{TextOf(field, "priceFromMinor")}-{TextOf(field, "priceToMinor")}";
        }

        Task<HttpResponseMessage> PutPricesAsync(IEnumerable<object> cells, int version) => System.Net.Http.Json.HttpClientJsonExtensions.PutAsJsonAsync(
            _harness.Owner, _harness.PricesUrl, new { fields = new[] { new { fieldId = _harness.Field, version, cells } } });

        Task<string> RowsAsync() => _harness.Matches.ScalarAsync<string>(
            $"SELECT string_agg(concat_ws(' ', day, from_minute, to_minute, price_per_hour_minor), ',' ORDER BY day, from_minute) FROM fields.hour_prices WHERE field_id = '{_harness.Field}'");
    }

    [Fact]
    public async Task New_hours_should_not_be_for_sale_until_they_get_a_price()
    {
        var saved = await _harness.SaveAsync(("hours", Hours("08:00", "02:00")));

        saved.GetProperty("fields").EnumerateArray().ShouldAllBe(f => f.GetProperty("hasPrices").GetBoolean() && f.GetProperty("hasHoursWithoutPrice").GetBoolean());
        var player = await _harness.Matches.PlayerAsync();
        (await CodeOf(await _harness.Matches.PostHoldAsync(player, _harness.Field, _harness.Tomorrow.AddHours(-3)))).ShouldBe("Bookings.OutsideOpeningHours");
        (await StartsAsync(_harness.Tomorrow.AddDays(1)))[0].ShouldBe("10:00");

        await _harness.SavePricesAsync(p => p ?? 4000);
        (await StartsAsync(_harness.Tomorrow.AddDays(1)))[0].ShouldBe("08:00");
    }

    // ---- photos ----

    [Fact]
    public async Task Photos_should_be_private_until_the_approval_and_unused_files_should_go()
    {
        var (first, second, unused) = (await PhotoAsync(), await PhotoAsync(), await PhotoAsync());
        (await BytesAsync(_harness.Owner, PhotoUrl(first))).ShouldBe(Jpeg);

        var change = await _harness.ChangeAsync(("photoIds", new[] { second, first }));
        (await files.KeysAsync($"complexes/{_harness.Complex.Id}")).Length.ShouldBe(2);
        (await _harness.Owner.GetAsync(PhotoUrl(unused))).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await _harness.Owner.GetAsync($"/api/v1/fields/photos/{first}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await BytesAsync(_harness.Admin, $"{Changes}/{change}/photos/{first}")).ShouldBe(Jpeg);
        (await _harness.Admin.GetAsync($"{Changes}/{change}/photos/{unused}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var later = await PhotoAsync();
        (await _harness.Admin.GetAsync($"{Changes}/{change}/photos/{later}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);   // not of this change

        await _harness.ApproveAsync(change);
        (await PhotosOfPlayersAsync()).ShouldBe([second, first]);
        (await CardAsync()).GetProperty("photoId").GetGuid().ShouldBe(second);
        (await BytesAsync(_harness.Matches.Api.CreateClient(), $"/api/v1/fields/photos/{first}")).ShouldBe(Jpeg);

        // One goes, one is new, the order changes; the old one stays until the approval.
        var third = await PhotoAsync();
        var next = await _harness.ChangeAsync(("photoIds", new[] { third, second }));   // the one that was never used goes
        (await files.KeysAsync($"complexes/{_harness.Complex.Id}")).Length.ShouldBe(3);
        await _harness.ApproveAsync(next);
        (await PhotosOfPlayersAsync()).ShouldBe([third, second]);
        (await files.KeysAsync($"complexes/{_harness.Complex.Id}")).ShouldBe(
            new[] { third, second }.Select(p => $"complexes/{_harness.Complex.Id}/{p}"), ignoreOrder: true);
        (await _harness.Admin.GetAsync($"{Changes}/{change}/photos/{first}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await CodeOf(await _harness.UploadAsync("%PDF-1.7\n"u8.ToArray()))).ShouldBe("Fields.FileTypeNotAllowed");
        (await CodeOf(await _harness.UploadAsync([.. Jpeg, .. new byte[10 * 1024 * 1024]]))).ShouldBe("Fields.FileTooLarge");
    }

    [Fact]
    public async Task A_photo_that_the_application_still_shows_should_not_be_deleted()
    {
        // An approved application and its complex share one file.
        var (application, photo) = (Guid.NewGuid(), await PhotoAsync());
        var key = $"complexes/{_harness.Complex.Id}/{photo}";
        await _harness.Matches.ExecuteAsync($"""
            DELETE FROM fields.photo_uploads WHERE id = '{photo}';
            INSERT INTO fields.complex_photos (id, complex_id, position, storage_key, content_type) VALUES ('{photo}', '{_harness.Complex.Id}', 0, '{key}', 'image/jpeg');
            INSERT INTO fields.applications (id, applicant_id, status, form, version, created_at, saved_at)
            VALUES ('{application}', '{Guid.NewGuid()}', 'Draft', '{"{}"}', 1, now(), now());
            INSERT INTO fields.application_files (id, application_id, kind, name, content_type, size_bytes, storage_key, uploaded_at)
            VALUES ('{photo}', '{application}', 'Photo', 'a', 'image/jpeg', 100, '{key}', now());
            """);

        await _harness.ApproveAsync(await _harness.ChangeAsync(("photoIds", Array.Empty<Guid>())));

        (await PhotosOfPlayersAsync()).ShouldBeEmpty();
        (await files.KeysAsync($"complexes/{_harness.Complex.Id}")).ShouldBe([key]);
        _harness.Matches.Api.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Twenty_unused_photos_should_be_the_limit_also_for_parallel_uploads()
    {
        var used = await PhotoAsync();
        await _harness.SaveAsync(("photoIds", new[] { used }));
        for (var i = 0; i < 17; i++)
        {
            await PhotoAsync();
        }

        var codes = await Task.WhenAll((await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _harness.UploadAsync(Jpeg)))).Select(CodeOf));

        codes.Count(c => c == "Created").ShouldBe(3);
        codes.Count(c => c == "Fields.TooManyPhotos").ShouldBe(3);
        (await files.KeysAsync($"complexes/{_harness.Complex.Id}")).Length.ShouldBe(21);
        await _harness.SaveAsync();
        (await files.KeysAsync($"complexes/{_harness.Complex.Id}")).ShouldBe([$"complexes/{_harness.Complex.Id}/{used}"]);
    }

    // ---- races ----

    [Fact]
    public async Task Of_several_admins_one_should_decide()
    {
        for (var round = 0; round < 4; round++)
        {
            var id = await _harness.ChangeAsync(("name", $"Ad {round}"));
            var admins = Enumerable.Range(0, 4).Select(_ => _harness.Matches.Api.ClientFor(Guid.NewGuid(), Roles.Admin)).ToList();

            var answers = await Task.WhenAll(admins.Select((admin, i) => i % 2 == 0 ? _harness.ApproveAsync(id, admin) : _harness.RejectAsync(id, admin: admin)));

            answers.Count(a => a.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
            (await Task.WhenAll(answers.Where(a => !a.IsSuccessStatusCode).Select(CodeOf))).ShouldAllBe(c => c == "Fields.ChangeNotWaiting");
            (await _harness.CountAsync($"fields.admin_actions WHERE change_id = '{id}'")).ShouldBe(1);
            var approved = Array.FindIndex(answers, a => a.IsSuccessStatusCode) % 2 == 0;
            (TextOf((await _harness.SettingsAsync()).GetProperty("visible"), "name") == $"Ad {round}").ShouldBe(approved);
        }
    }

    /// <summary>What becomes visible is always what the admin had on the screen.</summary>
    [Fact]
    public async Task An_approval_against_a_save_of_the_owner_should_never_show_what_nobody_has_seen()
    {
        for (var round = 0; round < 6; round++)
        {
            var id = await _harness.ChangeAsync(("name", $"Görünən {round}"));
            var form = await _harness.FormAsync(("name", $"Gizli {round}"));

            var approval = _harness.ApproveAsync(id);
            var save = _harness.PutSettingsAsync(form);
            var (approved, saved) = (await approval, await save);

            var settings = await _harness.SettingsAsync();
            TextOf(settings.GetProperty("visible"), "name").ShouldNotStartWith("Gizli");
            if (approved.IsSuccessStatusCode)
            {
                (await CodeOf(saved)).ShouldBe("Fields.SettingsChanged");
                TextOf(settings.GetProperty("visible"), "name").ShouldBe($"Görünən {round}");
            }
            else
            {
                (await CodeOf(approved)).ShouldBe("Fields.ChangeNotWaiting");
                TextOf(settings.GetProperty("waitingChange"), "name").ShouldBe($"Gizli {round}");
            }
        }
    }

    [Fact]
    public async Task Two_forms_at_once_should_leave_one_waiting_change()
    {
        var forms = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => _harness.FormAsync(("name", $"Ad {i}"))));

        var codes = await Task.WhenAll((await Task.WhenAll(forms.Select(f => _harness.PutSettingsAsync(f)))).Select(CodeOf));

        codes.Order().ShouldBe(["Fields.SettingsChanged", "Fields.SettingsChanged", "Fields.SettingsChanged", "Fields.SettingsChanged", "OK"]);
        (await _harness.CountAsync($"fields.complex_changes WHERE complex_id = '{_harness.Complex.Id}'")).ShouldBe(1);
    }

    [Fact]
    public async Task Nobody_should_take_an_hour_that_is_being_closed()
    {
        var late = _harness.Tomorrow.AddHours(13);
        var form = await _harness.FormAsync(("hours", Hours("10:00", "24:00")));
        var player = await _harness.Matches.PlayerAsync();

        var (saved, hold) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.PutSettingsAsync(form), () => _harness.Matches.PostHoldAsync(player, _harness.Field, late));
        (await CodeOf(saved)).ShouldBe("OK");
        (await CodeOf(hold)).ShouldBe("Bookings.OutsideOpeningHours");

        await _harness.SaveAsync(("hours", Hours("10:00", "02:00")));
        form = await _harness.FormAsync(("hours", Hours("10:00", "24:00")));
        (saved, var own) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.PutSettingsAsync(form), () => _harness.PostOwnAsync(_harness.Owner, late));
        (await CodeOf(saved), await CodeOf(own)).ShouldBe(("OK", "Bookings.OutsideOpeningHours"));

        // The other way round the hold is first and stays.
        await _harness.SaveAsync(("hours", Hours("10:00", "02:00")));
        form = await _harness.FormAsync(("hours", Hours("10:00", "24:00")));
        var (first, after) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.Matches.PostHoldAsync(player, _harness.Field, late), () => _harness.PutSettingsAsync(form));
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await JsonOf(after)).GetProperty("outsideHours").GetArrayLength().ShouldBe(1);
    }

    // ---- reading ----

    private string PhotoUrl(Guid id) => $"{Panel}/complexes/{_harness.Complex.Id}/photos/{id}";

    private async Task<Guid> PhotoAsync() => (await JsonOf(await _harness.UploadAsync(Jpeg))).GetProperty("id").GetGuid();

    private static async Task<byte[]> BytesAsync(HttpClient who, string url)
    {
        var response = await who.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        return await response.Content.ReadAsByteArrayAsync();
    }

    private async Task<JsonElement> PlayersSeeAsync() => await JsonOf(await _harness.Matches.Api.CreateClient().GetAsync($"/api/v1/fields/{_harness.Field}"));

    private async Task<List<Guid>> PhotosOfPlayersAsync() =>
        [.. (await PlayersSeeAsync()).GetProperty("field").GetProperty("photoIds").EnumerateArray().Select(p => p.GetGuid())];

    private static string NameOf(JsonElement card) => TextOf(card.GetProperty("field").GetProperty("complex"), "name");

    private static IEnumerable<string?> PartsOf(JsonElement change) => change.GetProperty("changed").EnumerateArray().Select(c => c.GetString());

    private async Task<List<JsonElement>> ItemsAsync(string tab) =>
        [.. (await JsonOf(await _harness.Admin.GetAsync($"{Changes}?tab={tab}&pageSize=100"))).GetProperty("items").EnumerateArray()];

    /// <summary>The row of A-05.</summary>
    private async Task<JsonElement> ComplexRowAsync()
    {
        for (var page = 1; ; page++)
        {
            var items = (await JsonOf(await _harness.Admin.GetAsync($"/api/v1/admin/complexes?pageSize=100&page={page}"))).GetProperty("items").EnumerateArray().ToList();
            items.ShouldNotBeEmpty();
            if (items.FirstOrDefault(i => i.GetProperty("id").GetGuid() == _harness.Complex.Id) is { ValueKind: JsonValueKind.Object } found)
            {
                return found;
            }
        }
    }

    private async Task<int> WaitingOnDashboardAsync() =>
        (await JsonOf(await _harness.Admin.GetAsync("/api/v1/admin/dashboard"))).GetProperty("fields").GetProperty("waitingChanges").GetInt32();

    /// <summary>The card of O-07.</summary>
    private async Task<JsonElement> CardAsync() => (await JsonOf(await _harness.Owner.GetAsync($"{Panel}/complexes"))).GetProperty("items")[0];

    /// <summary>The first and the last start of a day for players.</summary>
    private async Task<string[]> StartsAsync(DateTimeOffset day)
    {
        var hours = (await JsonOf(await _harness.Matches.Api.CreateClient().GetAsync($"/api/v1/fields/{_harness.Field}/hours?date={DateOf(day)}")))
            .GetProperty("hours").EnumerateArray().Select(h => TextOf(h, "time")).ToList();
        return [hours[0], hours[^1]];
    }
}
