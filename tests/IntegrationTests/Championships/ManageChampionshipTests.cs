using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Fields.Contracts;
using Npgsql;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>Drafts, publishing, editing, the statuses, their timers and the log (A-11, A-12).</summary>
[Collection(PostgresCollection.Name)]
public sealed class ManageChampionshipTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- drafts ----

    [Fact]
    public async Task A_draft_should_start_empty_and_be_saved_step_by_step()
    {
        var requestId = Guid.NewGuid();
        var created = await _harness.PostDraftAsync(new() { ["name"] = new { az = "  Qış   Kuboku " } }, requestId);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var draft = await JsonOf(created);
        var id = IdOf(draft);
        created.Headers.Location!.ToString().ShouldBe($"{AdminUrl}/{id}");
        (TextOf(draft, "status"), TextOf(draft, "version"), TextOf(draft, "teams"), TextOf(draft, "waiting")).ShouldBe(("Draft", "1", "0", "0"));
        draft.GetProperty("form").GetProperty("name").GetRawText().ShouldBe("""{"az":"Qış Kuboku","ru":null,"en":null}""");
        draft.GetProperty("form").GetProperty("prizesMinor").GetRawText().ShouldBe("""{"first":null,"second":null,"third":null}""");
        draft.GetProperty("draw").ValueKind.ShouldBe(JsonValueKind.Null);

        (await _harness.PostDraftAsync(new() { ["name"] = new { az = "Qış Kuboku" } }, requestId)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldFailAsync(
            await _harness.PostDraftAsync(new() { ["name"] = new { az = "Yay Kuboku" } }, requestId),
            HttpStatusCode.Conflict, "Championships.RequestIdReused");
        await ShouldFailAsync(await _harness.PostDraftAsync([], Guid.Empty), HttpStatusCode.BadRequest, "Validation.RequestId");

        // Numbers that do not fit together yet are fine in a draft.
        var saved = await JsonOf(await _harness.PutAsync(id, 1, _harness.Form(("places", 5), ("squadSize", 5), ("format", "7x7"))));
        TextOf(saved, "version").ShouldBe("2");
        TextOf(await JsonOf(await _harness.PutAsync(id, 2, _harness.Form(("places", 5), ("squadSize", 5), ("format", "7x7")))), "version")
            .ShouldBe("2");
        await ShouldFailAsync(await _harness.PutAsync(id, 1, _harness.Form()), HttpStatusCode.Conflict, "Championships.VersionConflict");
        (await _harness.LogAsync(id)).ShouldBe("DraftCreated");

        (await _harness.Admin.DeleteAsync($"{AdminUrl}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ShouldFailAsync(await _harness.Admin.GetAsync($"{AdminUrl}/{id}"), HttpStatusCode.NotFound, "Championships.NotFound");
        await ShouldFailAsync(
            await _harness.PostDraftAsync(new() { ["name"] = new { az = "Qış Kuboku" } }, requestId),
            HttpStatusCode.NotFound, "Championships.NotFound");
        (await _harness.LogAsync(id)).ShouldBe("DraftCreated DraftDeleted");
        (await _harness.DetailsAsync(id, "DraftDeleted")).ShouldBe("Qış Kuboku");
    }

    [Fact]
    public async Task Parallel_repeats_should_create_one_draft()
    {
        var (requestId, form) = (Guid.NewGuid(), _harness.Form());

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _harness.PostDraftAsync(form, requestId)));

        answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(7);
        (await Task.WhenAll(answers.Select(JsonOf))).Select(IdOf).Distinct().Count().ShouldBe(1);
    }

    [Theory]
    [InlineData("name", """{"az":"Qı"}""", "Validation.Name")]
    [InlineData("format", "\"8x8\"", "Validation.Format")]
    [InlineData("system", "\"1\"", "Validation.System")]
    [InlineData("places", "2", "Validation.Places")]
    [InlineData("startsOn", "\"9999-12-31\"", "Validation.StartsOn")]
    [InlineData("squadSize", "17", "Validation.SquadSize")]
    [InlineData("minTeamRating", "0", "Validation.MinTeamRating")]
    [InlineData("entryFeeMinor", "-1", "Validation.EntryFeeMinor")]
    [InlineData("prizesMinor", """{"first":1,"second":10000001,"third":null}""", "Validation.PrizesMinor")]
    [InlineData("complexIds", """["5a3d2c1e-0000-4000-8000-000000000001"]""", "Championships.ComplexNotFound")]
    public async Task A_wrong_value_should_not_be_saved(string field, string json, string code)
    {
        var value = JsonSerializer.Deserialize<JsonElement>(json);

        await ShouldFailAsync(await _harness.PostDraftAsync(new() { [field] = value }), HttpStatusCode.BadRequest, code);
        var id = await _harness.DraftAsync();
        await ShouldFailAsync(await _harness.ChangeAsync(id, (field, value)), HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task Only_admins_should_manage_championships()
    {
        var id = await _harness.DraftAsync();
        foreach (var role in new[] { Roles.Player, Roles.Owner, Roles.CompanyHr })
        {
            var client = _harness.Api.ClientFor(Guid.NewGuid(), role);
            (await client.GetAsync(AdminUrl)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.PostAsync($"{AdminUrl}/{id}/close", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.DeleteAsync($"{AdminUrl}/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await _harness.Api.ClientFor(null).GetAsync(AdminUrl)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- publishing ----

    [Fact]
    public async Task Publishing_should_need_a_complete_form_that_fits()
    {
        var empty = IdOf(await JsonOf(await _harness.PostDraftAsync([])));
        var incomplete = await RefusedAsync(await _harness.PublishAsync(empty), HttpStatusCode.BadRequest, "Championships.Incomplete");
        ListOf(incomplete, "fields").ShouldBe(
        [
            "name.az", "name.ru", "name.en", "format", "system", "places", "startsOn", "endsOn", "registrationUntil", "squadSize", "complexIds",
        ]);

        var today = _harness.Today;
        var wrong = await _harness.PublishAsync(await _harness.DraftAsync(
            ("format", "7x7"), ("squadSize", 6), ("places", 4), ("registrationUntil", today.AddDays(-1)), ("startsOn", today.AddDays(5)),
            ("endsOn", today.AddDays(4))));
        ListOf(await RefusedAsync(wrong, HttpStatusCode.BadRequest, "Championships.FormInvalid"), "fields")
            .ShouldBe(["places", "squadSize", "endsOn", "registrationUntil"]);

        await ShouldFailAsync(
            await _harness.PublishAsync(await _harness.DraftAsync(("corporateOnly", true))),
            HttpStatusCode.Conflict, "Championships.CorporateNotAvailable");

        var id = await _harness.DraftAsync();
        await JsonOf(await _harness.ChangeAsync(id, ("entryFeeMinor", 5000)));   // somebody saves after this admin looked
        await ShouldFailAsync(await _harness.DoAsync(id, "publish", new { version = 1 }), HttpStatusCode.Conflict, "Championships.VersionConflict");
        var published = await JsonOf(await _harness.PublishAsync(id));
        (TextOf(published, "status"), TextOf(published, "version")).ShouldBe(("Registration", "3"));
        published.GetProperty("publishedAt").GetDateTimeOffset().ShouldBe(_harness.Clock.GetUtcNow());

        TextOf(await RefusedAsync(await _harness.PublishAsync(id), HttpStatusCode.Conflict, "Championships.WrongStatus"), "currentStatus")
            .ShouldBe("Registration");
        await ShouldFailAsync(await _harness.Admin.DeleteAsync($"{AdminUrl}/{id}"), HttpStatusCode.Conflict, "Championships.WrongStatus");
        (await _harness.LogAsync(id)).ShouldBe("DraftCreated Published");
    }

    [Fact]
    public async Task After_publishing_only_some_values_should_change_and_each_change_should_be_in_the_log()
    {
        var today = _harness.Today;
        var id = await _harness.PublishedAsync();

        var locked = await _harness.ChangeAsync(
            id, ("name", new { az = "Yaz Kuboku", ru = "Весенний кубок", en = "Spring Cup" }), ("format", "6x6"), ("system", "League"),
            ("places", 16), ("squadSize", 8), ("corporateOnly", true), ("minTeamRating", 1300), ("entryFeeMinor", 1), ("prizesMinor", null));
        ListOf(await RefusedAsync(locked, HttpStatusCode.Conflict, "Championships.FieldsLocked"), "fields").ShouldBe(
            ["format", "system", "places", "squadSize", "corporateOnly", "minTeamRating", "entryFeeMinor", "prizesMinor"]);

        await ShouldFailAsync(await _harness.ChangeAsync(id, ("complexIds", Array.Empty<Guid>())), HttpStatusCode.BadRequest, "Championships.Incomplete");
        var past = await _harness.ChangeAsync(id, ("registrationUntil", today.AddDays(-1)));
        ListOf(await RefusedAsync(past, HttpStatusCode.BadRequest, "Championships.FormInvalid"), "fields")
            .ShouldBe(["registrationUntil"]);

        await JsonOf(await _harness.ChangeAsync(
            id, ("name", new { az = "Yaz Kuboku", ru = "Весенний кубок", en = "Spring Cup" }), ("startsOn", today.AddDays(21)),
            ("registrationUntil", today.AddDays(12))));
        (await _harness.DetailsAsync(id, "Changed")).ShouldBe(
            $"""
            name.az: Qış Kuboku → Yaz Kuboku
            name.ru: Зимний кубок → Весенний кубок
            name.en: Winter Cup → Spring Cup
            startsOn: {today.AddDays(20):yyyy-MM-dd} → {today.AddDays(21):yyyy-MM-dd}
            registrationUntil: {today.AddDays(10):yyyy-MM-dd} → {today.AddDays(12):yyyy-MM-dd}
            """.ReplaceLineEndings("\n"));

        await JsonOf(await _harness.DoAsync(id, "close"));
        var closed = await _harness.ChangeAsync(id, ("registrationUntil", today.AddDays(13)));
        ListOf(await RefusedAsync(closed, HttpStatusCode.Conflict, "Championships.FieldsLocked"), "fields")
            .ShouldBe(["registrationUntil"]);
        await JsonOf(await _harness.ChangeAsync(id, ("startsOn", today.AddDays(1))));   // the registration ended today
        var tooEarly = await _harness.ChangeAsync(id, ("startsOn", today));
        ListOf(await RefusedAsync(tooEarly, HttpStatusCode.BadRequest, "Championships.FormInvalid"), "fields")
            .ShouldBe(["registrationUntil"]);

        await JsonOf(await _harness.DoAsync(id, "cancel", new { reason = "Yağış" }));
        var renamed = await _harness.ChangeAsync(id, ("name", new { az = "Aaa", ru = "Bbb", en = "Ccc" }));
        ListOf(await RefusedAsync(renamed, HttpStatusCode.Conflict, "Championships.FieldsLocked"), "fields")
            .ShouldBe(["name.az", "name.ru", "name.en"]);
        (await _harness.LogAsync(id)).ShouldBe("DraftCreated Published Changed RegistrationClosed Changed Cancelled");
    }

    // ---- statuses ----

    [Fact]
    public async Task The_registration_should_end_by_itself_after_its_whole_last_day()
    {
        var last = _harness.Today.AddDays(10);
        var id = await _harness.PublishedAsync();
        (await _harness.TimersAsync(id)).ShouldBe([MidnightOf(last.AddDays(1)).AddSeconds(60)]);

        _harness.MoveTo(last, new TimeSpan(23, 59, 59));
        await _harness.TimerAsync(id);
        (await _harness.StatusAsync(id)).ShouldBe("Registration");

        await _harness.TimerAtAsync(id, last.AddDays(1));
        var closed = await _harness.AdminViewAsync(id);
        (TextOf(closed, "status"), TextOf(closed.GetProperty("form"), "registrationUntil")).ShouldBe(("Closed", $"{last:yyyy-MM-dd}"));
        await _harness.TimerAsync(id);   // delivered twice
        TextOf(await _harness.AdminViewAsync(id), "version").ShouldBe(TextOf(closed, "version"));
        (await _harness.LogAsync(id)).ShouldBe("DraftCreated Published");   // no admin did it
    }

    [Fact]
    public async Task A_timer_of_the_old_deadline_should_not_close_the_registration_after_the_deadline_moved()
    {
        var (old, moved) = (_harness.Today.AddDays(10), _harness.Today.AddDays(15));
        var id = await _harness.PublishedAsync();
        await JsonOf(await _harness.ChangeAsync(id, ("registrationUntil", moved)));
        (await _harness.TimersAsync(id)).ShouldBe(
            [MidnightOf(old.AddDays(1)).AddSeconds(60), MidnightOf(moved.AddDays(1)).AddSeconds(60)]);

        await _harness.TimerAtAsync(id, old.AddDays(1));
        (await _harness.StatusAsync(id)).ShouldBe("Registration");

        await _harness.TimerAtAsync(id, moved.AddDays(1));
        (await _harness.StatusAsync(id)).ShouldBe("Closed");
    }

    [Fact]
    public async Task An_earlier_deadline_should_close_the_registration_earlier()
    {
        var earlier = _harness.Today.AddDays(3);
        var id = await _harness.PublishedAsync();
        await JsonOf(await _harness.ChangeAsync(id, ("registrationUntil", earlier)));

        await _harness.TimerAtAsync(id, earlier.AddDays(1));

        (await _harness.StatusAsync(id)).ShouldBe("Closed");
    }

    [Fact]
    public async Task A_closed_registration_should_open_again_with_a_new_last_day()
    {
        var today = _harness.Today;
        var id = await _harness.PublishedAsync();
        object Until(int days) => new { registrationUntil = today.AddDays(days) };
        await ShouldFailAsync(await _harness.DoAsync(id, "reopen", Until(5)), HttpStatusCode.Conflict, "Championships.WrongStatus");

        var closed = await JsonOf(await _harness.DoAsync(id, "close"));
        (TextOf(closed, "status"), TextOf(closed.GetProperty("form"), "registrationUntil")).ShouldBe(("Closed", $"{today:yyyy-MM-dd}"));
        await ShouldFailAsync(await _harness.DoAsync(id, "close"), HttpStatusCode.Conflict, "Championships.WrongStatus");

        foreach (var days in new[] { -1, 20, 25 })   // over, the first day of play, later
        {
            var refused = await _harness.DoAsync(id, "reopen", Until(days));
            ListOf(await RefusedAsync(refused, HttpStatusCode.BadRequest, "Championships.FormInvalid"), "fields")
                .ShouldBe(["registrationUntil"]);
        }

        var open = await JsonOf(await _harness.DoAsync(id, "reopen", Until(12)));
        (TextOf(open, "status"), TextOf(open.GetProperty("form"), "registrationUntil"))
            .ShouldBe(("Registration", $"{today.AddDays(12):yyyy-MM-dd}"));
        (await _harness.LogAsync(id)).ShouldBe("DraftCreated Published RegistrationClosed RegistrationReopened");
        (await _harness.DetailsAsync(id, "RegistrationReopened")).ShouldBe($"registrationUntil: {today.AddDays(12):yyyy-MM-dd}");

        await _harness.TimerAtAsync(id, today.AddDays(11));   // the first deadline is still in the queue
        (await _harness.StatusAsync(id)).ShouldBe("Registration");
        await _harness.TimerAtAsync(id, today.AddDays(13));
        (await _harness.StatusAsync(id)).ShouldBe("Closed");

        // Today is a whole day more, until midnight.
        await JsonOf(await _harness.DoAsync(id, "reopen", Until(13)));
        (await _harness.StatusAsync(id)).ShouldBe("Registration");
    }

    [Fact]
    public async Task A_championship_without_groups_should_not_start()
    {
        var id = await _harness.PublishedAsync();
        await JsonOf(await _harness.DoAsync(id, "close"));

        await _harness.TimerAtAsync(id, _harness.Today.AddDays(20));

        (await _harness.StatusAsync(id)).ShouldBe("Closed");
        await ShouldFailAsync(await _harness.DoAsync(id, "finish"), HttpStatusCode.Conflict, "Championships.WrongStatus");
    }

    [Fact]
    public async Task A_cancellation_should_need_a_reason_and_end_everything()
    {
        var draft = await _harness.DraftAsync();
        await ShouldFailAsync(await _harness.DoAsync(draft, "cancel", new { reason = "Yağış" }), HttpStatusCode.Conflict, "Championships.WrongStatus");

        var id = await _harness.PublishedAsync();
        await ShouldFailAsync(await _harness.DoAsync(id, "cancel", new { reason = " ab " }), HttpStatusCode.BadRequest, "Validation.Reason");
        var cancelled = await JsonOf(await _harness.DoAsync(id, "cancel", new { reason = " Meydança təmirdədir " }));
        (TextOf(cancelled, "status"), TextOf(cancelled, "cancelReason")).ShouldBe(("Cancelled", "Meydança təmirdədir"));
        (await _harness.DetailsAsync(id, "Cancelled")).ShouldBe("Meydança təmirdədir");

        await _harness.TimerAtAsync(id, _harness.Today.AddDays(11));
        (await _harness.StatusAsync(id)).ShouldBe("Cancelled");
        await ShouldFailAsync(await _harness.DoAsync(id, "cancel", new { reason = "Yağış" }), HttpStatusCode.Conflict, "Championships.WrongStatus");
    }

    // ---- full complexes ----

    [Fact]
    public async Task Full_complexes_should_be_a_warning_for_the_saved_form()
    {
        var start = _harness.Today.AddDays(20);
        var complex = _harness.Api.Fields.Complex;
        _harness.Api.Fields.Load = (ids, format, from, to) =>
        {
            (ids.ShouldHaveSingleItem(), format, from, to).ShouldBe((complex.Id, "5x5", start, start.AddDays(7)));
            return new ComplexLoad(
                start.AddDays(1),
                [
                    new LoadedComplex(
                        complex.Id, complex.Name, IsHidden: false, HasField: true,
                        // 18:00 to 01:00 in Baku: the night belongs to the working day.
                        [new FullPeriod(start, MidnightOf(start).AddHours(18), MidnightOf(start).AddHours(25))]),
                ]);
        };

        var busy = await JsonOf(await _harness.Admin.GetAsync($"{AdminUrl}/{await _harness.DraftAsync()}/busy"));
        TextOf(busy, "checkedUntil").ShouldBe($"{start.AddDays(1):yyyy-MM-dd}");
        var item = busy.GetProperty("complexes").EnumerateArray().ShouldHaveSingleItem();
        (TextOf(item, "name"), TextOf(item, "isHidden"), TextOf(item, "hasField")).ShouldBe((complex.Name, "False", "True"));
        var period = item.GetProperty("periods").EnumerateArray().ShouldHaveSingleItem();
        (TextOf(period, "date"), TextOf(period, "from"), TextOf(period, "to")).ShouldBe(($"{start:yyyy-MM-dd}", "18:00", "01:00"));
        period.GetProperty("endsAt").GetDateTimeOffset().ShouldBe(MidnightOf(start).AddHours(25));

        // Fields is not even asked while something is missing.
        foreach (var name in new[] { "format", "startsOn", "endsOn", "complexIds" })
        {
            (await (await _harness.Admin.GetAsync($"{AdminUrl}/{await _harness.DraftAsync((name, null))}/busy")).Content.ReadAsStringAsync())
                .ShouldBe("""{"checkedUntil":null,"complexes":[]}""");
        }

        await ShouldFailAsync(await _harness.Admin.GetAsync($"{AdminUrl}/{Guid.NewGuid()}/busy"), HttpStatusCode.NotFound, "Championships.NotFound");
    }

    // ---- list and log ----

    [Fact]
    public async Task The_list_should_go_by_status_then_by_start()
    {
        var draft = await _harness.DraftAsync();
        var later = await _harness.PublishedAsync(("startsOn", _harness.Today.AddDays(22)));
        var sooner = await _harness.PublishedAsync();
        var closed = await _harness.PublishedAsync();
        await JsonOf(await _harness.DoAsync(closed, "close"));
        var cancelled = await _harness.PublishedAsync();
        await JsonOf(await _harness.DoAsync(cancelled, "cancel", new { reason = "Yağış" }));
        Guid[] mine = [sooner, later, closed, draft, cancelled];

        (await ListAsync(string.Empty)).Where(mine.Contains).ShouldBe(mine);
        (await ListAsync("&status=Draft")).Where(mine.Contains).ShouldBe([draft]);
        await ShouldFailAsync(await _harness.Admin.GetAsync($"{AdminUrl}?status=open"), HttpStatusCode.BadRequest, "Validation.Status");
        await ShouldFailAsync(await _harness.Admin.GetAsync($"{AdminUrl}?pageSize=101"), HttpStatusCode.BadRequest, "Validation.PageSize");
    }

    [Fact]
    public async Task The_log_should_refuse_every_change()
    {
        var id = await _harness.PublishedAsync();
        foreach (var sql in new[]
        {
            $"UPDATE championships.admin_actions SET details = 'x' WHERE championship_id = '{id}'",
            $"DELETE FROM championships.admin_actions WHERE championship_id = '{id}'",
            "TRUNCATE championships.admin_actions",
        })
        {
            (await Should.ThrowAsync<PostgresException>(() => _harness.ExecuteAsync(sql))).SqlState.ShouldBe("23001");
        }
    }

    [Fact]
    public async Task The_database_should_refuse_an_incomplete_championship_that_is_not_a_draft()
    {
        var id = await _harness.DraftAsync(("name", new { az = "Qış Kuboku" }));

        (await Should.ThrowAsync<PostgresException>(() => _harness.ExecuteAsync(
            $"UPDATE championships.championships SET status = 'Registration', published_at = now() WHERE id = '{id}'")))
            .ConstraintName.ShouldBe("ck_complete");
    }

    private async Task<List<Guid>> ListAsync(string filter)
    {
        var ids = new List<Guid>();
        for (var page = 1; ; page++)
        {
            var json = await JsonOf(await _harness.Admin.GetAsync($"{AdminUrl}?pageSize=100&page={page}{filter}"));
            ids.AddRange(json.GetProperty("items").EnumerateArray().Select(IdOf));
            if (ids.Count >= json.GetProperty("total").GetInt32())
            {
                return ids;
            }
        }
    }
}
