using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Bookings;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Identity;

/// <summary>HTTP contract of docs/api/admin-users.yaml over the real Api, real JWTs and the real database.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AdminUsersApiTests : IAsyncLifetime
{
    private const string Auth = "/api/v1/auth";
    private const string Users = "/api/v1/admin/users";
    private const string Why = "Checked by the test";

    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;
    private readonly string _adminPhone = TestSecrets.NewPhone();
    private Session _admin = null!;

    public AdminUsersApiTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _factory = new ApiFactory(postgres, new Dictionary<string, string?>
        {
            ["RateLimiting:AuthCodesPerIpPerMinute"] = "100000",
            ["RateLimiting:AuthVerifiesPerIpPerMinute"] = "100000",
            ["Identity:AdminPhones:0"] = _adminPhone,
        }, realAuth: true, clock: _clock);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
    }

    public async Task InitializeAsync() => _admin = await SignInAsync(_adminPhone);

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- access ----

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/{id}")]
    [InlineData("GET", "/{id}/actions")]
    [InlineData("POST", "/{id}/block")]
    [InlineData("POST", "/{id}/unblock")]
    [InlineData("POST", "/{id}/warn")]
    [InlineData("POST", "/{id}/clear-warning")]
    [InlineData("POST", "/{id}/phone")]
    [InlineData("POST", "/{id}/clear-login-lock")]
    [InlineData("POST", "/{id}/roles/Admin/grant")]
    [InlineData("POST", "/{id}/roles/Admin/revoke")]
    public async Task Only_an_admin_should_get_in(string method, string route)
    {
        var player = await SignInAsync(TestSecrets.NewPhone());
        var url = Users + route.Replace("{id}", player.Id.ToString());
        var body = new { reason = Why, phone = TestSecrets.NewPhone() };

        (await SendAsync(method, url, token: null, body)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(method, url, player.Access, body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await LogOfAsync(player.Id)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("block")]
    [InlineData("unblock")]
    [InlineData("warn")]
    [InlineData("clear-warning")]
    [InlineData("phone")]
    [InlineData("clear-login-lock")]
    [InlineData("roles/Owner/grant")]
    [InlineData("roles/Owner/revoke")]
    public async Task Every_action_should_need_a_reason(string action)
    {
        var user = await SignInAsync(TestSecrets.NewPhone());
        var phone = TestSecrets.NewPhone();

        var missing = await ActAsync(user.Id, action, new { phone });
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var blank = await ActAsync(user.Id, action, new { phone, reason = "    " });
        blank.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(blank)).ShouldBe("Validation.Reason");
    }

    [Fact]
    public async Task Bad_input_should_name_the_field_and_an_unknown_user_should_get_404()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());

        (await CodeOf(await ActAsync(user.Id, "block", new { reason = Why, days = 0 }))).ShouldBe("Validation.Days");
        (await CodeOf(await ActAsync(user.Id, "phone", new { reason = Why, phone = "050" }))).ShouldBe("Validation.Phone");
        (await CodeOf(await ActAsync(user.Id, "roles/King/grant"))).ShouldBe("Validation.Role");
        (await CodeOf(await GetAsync($"{Users}?role=King"))).ShouldBe("Validation.Role");
        (await CodeOf(await GetAsync($"{Users}?status=Gone"))).ShouldBe("Validation.Status");
        (await CodeOf(await GetAsync($"{Users}?search=T"))).ShouldBe("Validation.Search");
        (await CodeOf(await GetAsync($"{Users}?search=---"))).ShouldBe("Validation.Search");
        (await CodeOf(await GetAsync($"{Users}?pageSize=101"))).ShouldBe("Validation.PageSize");
        (await CodeOf(await GetAsync($"{Users}?page=0"))).ShouldBe("Validation.Page");

        var unknown = await ActAsync(Guid.NewGuid(), "warn");
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOf(unknown)).ShouldBe("Identity.AccountNotFound");
        (await GetAsync($"{Users}/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync($"{Users}/{Guid.NewGuid()}/actions")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---- list and card ----

    [Fact]
    public async Task The_list_and_the_card_should_show_the_profile_and_find_it_by_name()
    {
        var tag = string.Concat(Guid.NewGuid().ToString("N").Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        var phone = TestSecrets.NewPhone();
        var rated = await SignInAsync(phone);
        var fresh = await SignInAsync(TestSecrets.NewPhone());
        foreach (var (user, name) in new[] { (rated, $"Tural {tag}"), (fresh, $"Əli {tag}") })
        {
            (await SendAsync("POST", "/api/v1/players/me", user.Access,
                new { name, position = "Forward", district = "Xətai", experience = "Rare" })).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        await using (var command = _postgres.DataSource.CreateCommand(
            $"UPDATE players.players SET rating = 1390, rated_matches = 18 WHERE id = '{rated.Id}'"))
        {
            await command.ExecuteNonQueryAsync();
        }

        var list = await JsonOf(await GetAsync($"{Users}?search={tag.ToUpperInvariant()}"));
        list.GetProperty("total").GetInt32().ShouldBe(2);
        var newest = list.GetProperty("items")[0].GetProperty("player");
        newest.GetProperty("name").GetString().ShouldBe($"Əli {tag}");
        newest.GetProperty("isNew").GetBoolean().ShouldBeTrue();
        newest.GetProperty("rating").ValueKind.ShouldBe(JsonValueKind.Null);
        list.GetProperty("items")[1].GetProperty("player").GetProperty("rating").GetInt32().ShouldBe(1390);
        (await TotalAsync($"search=eli%20{tag}")).ShouldBe(1);
        (await TotalAsync($"search={tag}&role=Owner")).ShouldBe(0);
        (await TotalAsync($"search={tag}&pageSize=1&page=2")).ShouldBe(2);

        var card = (await JsonOf(await GetAsync($"{Users}/{rated.Id}"))).GetProperty("player");
        card.GetProperty("name").GetString().ShouldBe($"Tural {tag}");
        card.GetProperty("hasPhoto").GetBoolean().ShouldBeFalse();
        (await JsonOf(await GetAsync($"{Users}/{_admin.Id}"))).GetProperty("player").ValueKind.ShouldBe(JsonValueKind.Null);
        list.GetProperty("items")[0].GetProperty("matches").GetInt32().ShouldBe(0);
        var withoutProfile = (await JsonOf(await GetAsync($"{Users}?role=Admin&pageSize=100"))).GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == _admin.Id);
        (withoutProfile.GetProperty("matches").ValueKind, withoutProfile.GetProperty("noShows").ValueKind).ShouldBe((JsonValueKind.Null, JsonValueKind.Null));
    }

    [Fact]
    public async Task A_name_that_over_1000_players_have_should_be_refused()
    {
        var tag = string.Concat(Guid.NewGuid().ToString("N").Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));
        async Task AddAsync(int count)
        {
            await using var command = _postgres.DataSource.CreateCommand($"""
                INSERT INTO players.players (id, name, name_search, position, district, experience, rating, rated_matches, selfie_status, created_at)
                SELECT gen_random_uuid(), '{tag}', '{tag}', 'Forward', 'Xəzər', 'Rare', 1100, 0, 'None', now() FROM generate_series(1, {count})
                """);
            await command.ExecuteNonQueryAsync();
        }

        await AddAsync(1000);
        (await TotalAsync($"search={tag}")).ShouldBe(0, "profiles without users");
        await AddAsync(1);
        (await CodeOf(await GetAsync($"{Users}?search={tag}"))).ShouldBe("Identity.SearchTooBroad");
    }

    [Fact]
    public async Task The_list_should_find_by_phone_filter_page_and_mask_the_number()
    {
        var phone = TestSecrets.NewPhone();
        var user = await SignInAsync(phone);
        await ActAsync(user.Id, "roles/Owner/grant");

        foreach (var search in new[] { phone, "0" + phone[4..], phone[^4..], $"{phone[..6]} {phone[6..]}" })
        {
            var found = await JsonOf(await GetAsync($"{Users}?search={Uri.EscapeDataString(search)}"));
            found.GetProperty("total").GetInt32().ShouldBe(1, search);
            var item = found.GetProperty("items")[0];
            item.GetProperty("id").GetGuid().ShouldBe(user.Id);
            item.GetProperty("number").GetInt64().ShouldBeGreaterThan(100_000);
            item.GetProperty("phone").GetString().ShouldBe($"+994 50 ••• •• {phone[^2..]}");
            item.GetProperty("status").GetString().ShouldBe("Active");
            item.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ShouldBe([Roles.Owner, Roles.Player]);
        }

        var last = phone[^4..];
        (await TotalAsync($"search={last}&role=Owner")).ShouldBe(1);
        (await TotalAsync($"search={last}&role=Staff")).ShouldBe(0);
        (await TotalAsync($"search={last}&status=Active")).ShouldBe(1);
        await ActAsync(user.Id, "warn");
        (await TotalAsync($"search={last}&status=Active")).ShouldBe(0);
        (await TotalAsync($"search={last}&status=Warned")).ShouldBe(1);
        await ActAsync(user.Id, "block", new { reason = Why, days = 1 });
        (await TotalAsync($"search={last}&status=Warned")).ShouldBe(0);
        (await TotalAsync($"search={last}&status=Blocked")).ShouldBe(1);

        var first = await JsonOf(await GetAsync($"{Users}?pageSize=1"));
        var second = await JsonOf(await GetAsync($"{Users}?pageSize=1&page=2"));
        first.GetProperty("items").GetArrayLength().ShouldBe(1);
        first.GetProperty("total").GetInt32().ShouldBeGreaterThan(1);
        first.GetProperty("items")[0].GetProperty("number").GetInt64()
            .ShouldBeGreaterThan(second.GetProperty("items")[0].GetProperty("number").GetInt64());
    }

    [Fact]
    public async Task A_warning_should_show_on_the_card_and_come_off()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());

        (await ActAsync(user.Id, "warn", new { reason = "  Missed a match  " })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var warned = await CardAsync(user.Id);
        warned.GetProperty("status").GetString().ShouldBe("Warned");
        warned.GetProperty("warning").GetProperty("reason").GetString().ShouldBe("Missed a match");
        (await GetMeAsync(user.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);   // a warning limits nothing

        (await ActAsync(user.Id, "clear-warning")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ActAsync(user.Id, "clear-warning")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var clear = await CardAsync(user.Id);
        clear.GetProperty("status").GetString().ShouldBe("Active");
        clear.GetProperty("warning").ValueKind.ShouldBe(JsonValueKind.Null);
        (await LogOfAsync(user.Id)).ShouldBe(["WarningCleared", "Warned"]);   // the second clear changed nothing
    }

    // ---- block ----

    [Fact]
    public async Task A_block_should_end_every_session_at_once_and_tell_the_user_why_and_until_when()
    {
        var phone = TestSecrets.NewPhone();
        var user = await SignInAsync(phone);
        _clock.Advance(TimeSpan.FromSeconds(61));
        var other = await SignInAsync(phone);
        var until = _clock.GetUtcNow().AddDays(7);

        (await ActAsync(user.Id, "block", new { reason = "Missed 2 matches", days = 7 })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var session in new[] { user, other })
        {
            (await GetMeAsync(session.Access)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            var refresh = await RefreshAsync(session.Refresh);
            refresh.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            var problem = await JsonOf(refresh);
            problem.GetProperty("code").GetString().ShouldBe("Identity.UserBlocked");
            problem.GetProperty("blockReason").GetString().ShouldBe("Missed 2 matches");
            problem.GetProperty("blockedUntil").GetDateTimeOffset().ShouldBe(until, TimeSpan.FromSeconds(1));
        }

        _clock.Advance(TimeSpan.FromSeconds(61));
        (await TrySignInAsync(phone)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var card = await CardAsync(user.Id);
        card.GetProperty("status").GetString().ShouldBe("Blocked");
        card.GetProperty("block").GetProperty("reason").GetString().ShouldBe("Missed 2 matches");
    }

    [Fact]
    public async Task A_timed_block_should_end_by_its_date_without_bringing_old_sessions_back()
    {
        var phone = TestSecrets.NewPhone();
        var user = await SignInAsync(phone);
        await ActAsync(user.Id, "block", new { reason = Why, days = 1 });

        _clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        (await TrySignInAsync(phone)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _clock.Advance(TimeSpan.FromSeconds(61));

        (await RefreshAsync(user.Refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var again = await SignInAsync(phone);
        (await GetMeAsync(again.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _admin = await SignInAsync(_adminPhone);   // the admin's own 15 minutes are over too
        var card = await CardAsync(user.Id);
        card.GetProperty("status").GetString().ShouldBe("Active");
        card.GetProperty("block").ValueKind.ShouldBe(JsonValueKind.Null);
        (await TotalAsync($"search={phone[^4..]}&status=Blocked")).ShouldBe(0);
    }

    [Fact]
    public async Task A_permanent_block_should_last_until_an_admin_ends_it()
    {
        var phone = TestSecrets.NewPhone();
        var user = await SignInAsync(phone);
        await ActAsync(user.Id, "block");

        _clock.Advance(TimeSpan.FromDays(5000));
        var refused = await TrySignInAsync(phone);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await JsonOf(refused)).GetProperty("blockedUntil").ValueKind.ShouldBe(JsonValueKind.Null);

        _admin = await SignInAsync(_adminPhone);
        (await ActAsync(user.Id, "unblock")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _clock.Advance(TimeSpan.FromSeconds(61));
        (await TrySignInAsync(phone)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_admin_should_not_block_their_own_account()
    {
        var response = await ActAsync(_admin.Id, "block");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("Identity.CannotBlockSelf");
        (await GetMeAsync(_admin.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refreshes_racing_a_block_should_leave_no_live_session()
    {
        for (var round = 0; round < 10; round++)
        {
            var user = await SignInAsync(TestSecrets.NewPhone());

            var refresh = RefreshAsync(user.Refresh);
            var block = ActAsync(user.Id, "block");
            (await block).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            var refreshed = await refresh;

            (await ScalarAsync("SELECT count(*) FROM identity.refresh_tokens WHERE user_id = @id AND revoked_at IS NULL", user.Id))
                .ShouldBe(0L);
            if (refreshed.StatusCode == HttpStatusCode.OK)
            {
                var access = (await JsonOf(refreshed)).GetProperty("accessToken").GetString()!;
                (await GetMeAsync(access)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }
            else
            {
                refreshed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            }
        }
    }

    // ---- roles ----

    [Fact]
    public async Task A_role_change_should_keep_the_session_and_arrive_with_the_next_refresh()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());

        (await ActAsync(user.Id, "roles/Owner/grant")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ActAsync(user.Id, "roles/Owner/grant")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetMeAsync(user.Access)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var refreshed = await JsonOf(await RefreshAsync(user.Refresh));
        RolesOf(refreshed).ShouldBe([Roles.Owner, Roles.Player]);
        (await GetMeAsync(refreshed.GetProperty("accessToken").GetString()!)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ActAsync(user.Id, "roles/Owner/revoke")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var second = await JsonOf(await RefreshAsync(refreshed.GetProperty("refreshToken").GetString()!));
        RolesOf(second).ShouldBe([Roles.Player]);
        (await LogOfAsync(user.Id)).ShouldBe(["RoleRevoked", "RoleGranted"]);   // the repeated grant is not logged

        var player = await ActAsync(user.Id, "roles/Player/revoke");
        player.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(player)).ShouldBe("Identity.PlayerRoleRequired");
    }

    [Fact]
    public async Task The_last_admin_who_is_not_blocked_should_keep_the_role()
    {
        await LeaveOnlyThisAdminAsync();
        var other = await SignInAsync(TestSecrets.NewPhone());
        await ActAsync(other.Id, "roles/Admin/grant");
        await ActAsync(other.Id, "block");   // a blocked admin does not count

        var last = await ActAsync(_admin.Id, "roles/Admin/revoke");
        last.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(last)).ShouldBe("Identity.LastAdmin");

        await ActAsync(other.Id, "unblock");
        (await ActAsync(_admin.Id, "roles/Admin/revoke")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetAsync(Users)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);   // out at once
    }

    [Theory]
    [InlineData("roles/Admin/revoke")]
    [InlineData("block")]
    public async Task Two_admins_removing_each_other_should_leave_exactly_one(string action)
    {
        await LeaveOnlyThisAdminAsync();
        for (var round = 0; round < 10; round++)
        {
            var phone = TestSecrets.NewPhone();
            var second = await SignInAsync(phone);
            await ActAsync(second.Id, "roles/Admin/grant");
            second = await RefreshedAsync(second);

            var responses = await Task.WhenAll(
                ActAsync(second.Id, action),
                SendAsync("POST", $"{Users}/{_admin.Id}/{action}", second.Access, new { reason = Why }));

            responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
            // The loser is refused under the lock (403) or, if it came later, by its ended token (401).
            responses.Count(r => r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized).ShouldBe(1);
            (await ScalarAsync("""
                SELECT count(*) FROM identity.user_roles r JOIN identity.users u ON u.id = r.user_id
                WHERE r.role = 'Admin' AND u.status = 'Active'
                """)).ShouldBe(1L);

            if (responses[1].StatusCode == HttpStatusCode.NoContent)
            {
                _admin = second;
            }
        }
    }

    [Fact]
    public async Task The_configuration_should_not_give_back_an_Admin_role_an_admin_took_away()
    {
        var second = await SignInAsync(TestSecrets.NewPhone());
        await ActAsync(second.Id, "roles/Admin/grant");
        second = await RefreshedAsync(second);
        (await SendAsync("POST", $"{Users}/{_admin.Id}/roles/Admin/revoke", second.Access, new { reason = Why }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _clock.Advance(TimeSpan.FromSeconds(61));

        var signIn = await JsonOf(await TrySignInAsync(_adminPhone));

        RolesOf(signIn).ShouldBe([Roles.Player]);
    }

    // ---- phone and sign-in lock ----

    [Fact]
    public async Task A_phone_change_should_end_every_session_and_move_the_account_to_the_new_number()
    {
        var oldPhone = TestSecrets.NewPhone();
        var newPhone = TestSecrets.NewPhone();
        var user = await SignInAsync(oldPhone);
        _clock.Advance(TimeSpan.FromSeconds(61));
        await _client.PostAsJsonAsync($"{Auth}/otp", new { phone = oldPhone });   // an open code of the old number

        (await ActAsync(user.Id, "phone", new { reason = Why, phone = newPhone })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetMeAsync(user.Access)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await RefreshAsync(user.Refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var openCode = await _client.PostAsJsonAsync($"{Auth}/otp/verify",
            new { phone = oldPhone, code = _factory.Sms.CodeFor(oldPhone), client = "mobile" });
        (await CodeOf(openCode)).ShouldBe("Identity.CodeExpired");
        (await SignInAsync(newPhone)).Id.ShouldBe(user.Id);

        var history = (await CardAsync(user.Id)).GetProperty("phoneHistory").EnumerateArray().ToList();
        history.Select(h => h.GetProperty("phone").GetString())
            .ShouldBe([$"+994 50 ••• •• {newPhone[^2..]}", $"+994 50 ••• •• {oldPhone[^2..]}"]);
        history[0].GetProperty("until").ValueKind.ShouldBe(JsonValueKind.Null);
        history[1].GetProperty("until").GetDateTimeOffset().ShouldBe(history[0].GetProperty("since").GetDateTimeOffset());
        (await LogOfAsync(user.Id)).ShouldBe(["PhoneChanged"]);
    }

    [Fact]
    public async Task A_number_of_another_account_should_be_refused()
    {
        var taken = TestSecrets.NewPhone();
        await SignInAsync(taken);
        var user = await SignInAsync(TestSecrets.NewPhone());

        var response = await ActAsync(user.Id, "phone", new { reason = Why, phone = taken });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(response)).ShouldBe("Identity.PhoneTaken");
        (await GetMeAsync(user.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Clearing_the_login_lock_should_let_the_user_request_a_code_again()
    {
        var phone = TestSecrets.NewPhone();
        var user = await SignInAsync(phone);
        for (var round = 0; round < 2; round++)
        {
            _clock.Advance(TimeSpan.FromSeconds(61));
            await _client.PostAsJsonAsync($"{Auth}/otp", new { phone });
            var wrong = _factory.Sms.CodeFor(phone) == "000000" ? "111111" : "000000";
            for (var i = 0; i < 5; i++)
            {
                await _client.PostAsJsonAsync($"{Auth}/otp/verify", new { phone, code = wrong, client = "mobile" });
            }
        }

        _clock.Advance(TimeSpan.FromSeconds(61));
        (await _client.PostAsJsonAsync($"{Auth}/otp", new { phone })).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CardAsync(user.Id)).GetProperty("loginLockedUntil").GetDateTimeOffset().ShouldBeGreaterThan(_clock.GetUtcNow());

        (await ActAsync(user.Id, "clear-login-lock")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await CardAsync(user.Id)).GetProperty("loginLockedUntil").ValueKind.ShouldBe(JsonValueKind.Null);
        _clock.Advance(TimeSpan.FromSeconds(1));
        (await TrySignInAsync(phone)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- log ----

    [Fact]
    public async Task The_log_should_say_who_did_what_when_and_why()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());
        await ActAsync(user.Id, "roles/Staff/grant", new { reason = "Works at the field" });
        _clock.Advance(TimeSpan.FromSeconds(1));
        await ActAsync(user.Id, "block", new { reason = "Rude", days = 3 });

        var page = await JsonOf(await GetAsync($"{Users}/{user.Id}/actions"));

        page.GetProperty("total").GetInt32().ShouldBe(2);
        var block = page.GetProperty("items")[0];
        block.GetProperty("action").GetString().ShouldBe("Blocked");
        block.GetProperty("reason").GetString().ShouldBe("Rude");
        block.GetProperty("at").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow(), TimeSpan.FromMilliseconds(1));
        block.GetProperty("blockedUntil").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow().AddDays(3), TimeSpan.FromMilliseconds(1));
        block.GetProperty("admin").GetProperty("id").GetGuid().ShouldBe(_admin.Id);
        block.GetProperty("admin").GetProperty("phone").GetString().ShouldBe($"+994 50 ••• •• {_adminPhone[^2..]}");
        var grant = page.GetProperty("items")[1];
        grant.GetProperty("action").GetString().ShouldBe("RoleGranted");
        grant.GetProperty("role").GetString().ShouldBe(Roles.Staff);
    }

    [Theory]
    [InlineData("UPDATE identity.admin_actions SET reason = 'other'")]
    [InlineData("DELETE FROM identity.admin_actions")]
    [InlineData("TRUNCATE identity.admin_actions")]
    public async Task The_database_should_refuse_to_change_the_log(string sql)
    {
        var user = await SignInAsync(TestSecrets.NewPhone());
        await ActAsync(user.Id, "warn");

        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(sql))).Message.ShouldContain("append-only");

        (await LogOfAsync(user.Id)).ShouldBe(["Warned"]);
    }

    [Fact]
    public async Task When_the_log_line_cannot_be_written_the_action_should_not_happen()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());
        await ExecuteAsync("ALTER TABLE identity.admin_actions ADD CONSTRAINT ck_test CHECK (reason <> 'refuse this line')");
        try
        {
            (await ActAsync(user.Id, "block", new { reason = "refuse this line" })).StatusCode
                .ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE identity.admin_actions DROP CONSTRAINT ck_test");
        }

        (await GetMeAsync(user.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RefreshAsync(user.Refresh)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- helpers ----

    private sealed record Session(Guid Id, string Access, string Refresh);

    private static Session SessionOf(JsonElement body) => new(
        body.GetProperty("user").GetProperty("id").GetGuid(),
        body.GetProperty("accessToken").GetString()!,
        body.GetProperty("refreshToken").GetString()!);

    private async Task<HttpResponseMessage> TrySignInAsync(string phone)
    {
        (await _client.PostAsJsonAsync($"{Auth}/otp", new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return await _client.PostAsJsonAsync(
            $"{Auth}/otp/verify", new { phone, code = _factory.Sms.CodeFor(phone), client = "mobile" });
    }

    private async Task<Session> SignInAsync(string phone)
    {
        var response = await TrySignInAsync(phone);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return SessionOf(await JsonOf(response));
    }

    private Task<HttpResponseMessage> RefreshAsync(string token) =>
        _client.PostAsJsonAsync($"{Auth}/refresh", new { refreshToken = token });

    private async Task<Session> RefreshedAsync(Session session) => SessionOf(await JsonOf(await RefreshAsync(session.Refresh)));

    private Task<HttpResponseMessage> GetMeAsync(string access) => SendAsync("GET", $"{Auth}/me", access);

    private Task<HttpResponseMessage> GetAsync(string url) => SendAsync("GET", url, _admin.Access);

    private Task<HttpResponseMessage> ActAsync(Guid userId, string action, object? body = null) =>
        SendAsync("POST", $"{Users}/{userId}/{action}", _admin.Access, body ?? new { reason = Why });

    private Task<HttpResponseMessage> SendAsync(string method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (method == "POST")
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private async Task<JsonElement> CardAsync(Guid userId) => await JsonOf(await GetAsync($"{Users}/{userId}"));

    private async Task<int> TotalAsync(string query) =>
        (await JsonOf(await GetAsync($"{Users}?{query}"))).GetProperty("total").GetInt32();

    private async Task<string[]> LogOfAsync(Guid userId)
    {
        await using var command = _postgres.DataSource.CreateCommand(
            "SELECT action FROM identity.admin_actions WHERE user_id = @id ORDER BY at DESC, ctid DESC");
        command.Parameters.AddWithValue("id", userId);
        await using var reader = await command.ExecuteReaderAsync();
        var actions = new List<string>();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString(0));
        }

        return [.. actions];
    }

    /// <summary>Other tests of the run leave admins behind in the shared database.</summary>
    private Task LeaveOnlyThisAdminAsync() =>
        ExecuteAsync($"DELETE FROM identity.user_roles WHERE role = 'Admin' AND user_id <> '{_admin.Id}'");

    private async Task ExecuteAsync(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql, Guid? id = null)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        if (id is { } value)
        {
            command.Parameters.AddWithValue("id", value);
        }

        return await command.ExecuteScalarAsync();
    }

    private static string[] RolesOf(JsonElement session) =>
        session.GetProperty("user").GetProperty("roles").EnumerateArray().Select(r => r.GetString()!).ToArray();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> CodeOf(HttpResponseMessage response) =>
        (await JsonOf(response)).GetProperty("code").GetString();
}
