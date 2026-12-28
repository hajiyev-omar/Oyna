using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Fields.Contracts;
using IntegrationTests.Bookings;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Access;

/// <summary>O-11 over real sign-in: the role Staff in the token follows the assignments.</summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffApiTests : IAsyncLifetime
{
    private const string StaffUrl = "/api/v1/owner/staff";

    private readonly PostgresFixture _postgres;
    private readonly ApiFactory _api;
    private readonly HttpClient _client;
    private readonly ComplexCard _arena = new(Guid.NewGuid(), "Arena", "Küç. 1", []);
    private readonly ComplexCard _park = new(Guid.NewGuid(), "Park", "Küç. 2", []);
    private (Guid Id, string Access) _owner;

    public StaffApiTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _api = new ApiFactory(postgres, new()
        {
            ["RateLimiting:AuthCodesPerIpPerMinute"] = "100000",
            ["RateLimiting:AuthVerifiesPerIpPerMinute"] = "100000",
            ["Identity:ResendInterval"] = "00:00:00",
        }, realAuth: true);
        _client = _api.CreateClient();
    }

    public async Task InitializeAsync() => _owner = await OwnerAsync(_arena, _park);

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task A_person_added_by_phone_should_sign_in_as_staff()
    {
        var phone = TestSecrets.NewPhone();

        var added = await AddAsync(_arena, phone);

        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        var member = (await ItemsAsync()).ShouldHaveSingleItem();
        (Text(member, "phone"), Text(member, "name"), Text(member, "role"), Text(member, "complexName")).ShouldBe((phone, "Vüqar", "Scanner", "Arena"));
        (member.GetProperty("scansThisMonth").GetInt32(), member.GetProperty("lastActiveAt").ValueKind).ShouldBe((0, JsonValueKind.Null));
        await WaitForRolesAsync(phone, "Player", "Staff");
        (await SignInAsync(phone)).Roles.ShouldBe(["Player", "Staff"]);
    }

    [Fact]
    public async Task An_account_that_exists_should_get_the_role_and_a_log_line_and_lose_the_old_access_token()
    {
        var phone = TestSecrets.NewPhone();
        var person = await SignInAsync(phone);

        (await AddAsync(_arena, phone)).StatusCode.ShouldBe(HttpStatusCode.Created);
        await WaitForRolesAsync(phone, "Player", "Staff");

        (await SendAsync(HttpMethod.Get, "/api/v1/auth/me", person.Access)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ScalarAsync<string>(
            $"SELECT string_agg(action || ':' || role || ':' || (admin_id = '{_owner.Id}'), ',') FROM identity.admin_actions WHERE user_id = '{person.Id}'"))
            .ShouldBe("RoleGranted:Staff:true");
    }

    [Fact]
    public async Task Adding_again_should_be_safe_and_another_role_should_be_refused()
    {
        var phone = TestSecrets.NewPhone();
        await AddAsync(_arena, phone);

        (await AddAsync(_arena, phone, name: "  Vüqar ")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var other = await AddAsync(_arena, phone, role: "Manager");
        (other.StatusCode, await CodeOf(other)).ShouldBe((HttpStatusCode.Conflict, "Access.AlreadyStaff"));
        (await AddAsync(_park, phone, role: "Manager")).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ItemsAsync()).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("+99450000", "Vüqar", "Scanner", "Validation.Phone")]
    [InlineData("+994500001234\n1", "Vüqar", "Scanner", "Validation.Phone")]
    [InlineData("+994500001234", "V", "Scanner", "Validation.Name")]
    [InlineData("+994500001234", "Vüqar", "Owner", "Validation.Role")]
    [InlineData("+994500001234", "Vüqar", "0", "Validation.Role")]
    public async Task Bad_input_should_name_the_field(string phone, string name, string role, string code) =>
        (await CodeOf(await AddAsync(_arena, phone, name, role))).ShouldBe(code);

    [Fact]
    public async Task Only_the_owner_of_the_complex_should_see_and_change_its_staff()
    {
        var phone = TestSecrets.NewPhone();
        var id = (await JsonOf(await AddAsync(_arena, phone))).GetProperty("id").GetGuid();
        var other = await OwnerAsync(new ComplexCard(Guid.NewGuid(), "Other", "Küç. 3", []));
        var player = await SignInAsync(TestSecrets.NewPhone());

        (await ItemsAsync(other.Access)).ShouldBeEmpty();
        (await CodeOf(await AddAsync(_arena, phone, token: other.Access))).ShouldBe("Access.ComplexNotFound");
        (await CodeOf(await RemoveAsync(id, other.Access))).ShouldBe("Access.StaffNotFound");
        (await CodeOf(await RemoveAsync(Guid.NewGuid()))).ShouldBe("Access.StaffNotFound");
        (await SendAsync(HttpMethod.Get, StaffUrl, player.Access)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AddAsync(_arena, phone, token: player.Access)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await RemoveAsync(id, player.Access)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, StaffUrl, token: null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ItemsAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_role_should_stay_until_the_last_complex_removes_the_person()
    {
        var phone = TestSecrets.NewPhone();
        var arena = (await JsonOf(await AddAsync(_arena, phone))).GetProperty("id").GetGuid();
        var park = (await JsonOf(await AddAsync(_park, phone))).GetProperty("id").GetGuid();
        await WaitForRolesAsync(phone, "Player", "Staff");

        (await RemoveAsync(arena)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RemoveAsync(arena)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ItemsAsync()).ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(park);
        await Task.Delay(300);
        await WaitForRolesAsync(phone, "Player", "Staff");

        await RemoveAsync(park);
        await WaitForRolesAsync(phone, "Player");
        (await AddAsync(_arena, phone, role: "Manager")).StatusCode.ShouldBe(HttpStatusCode.Created);
        await WaitForRolesAsync(phone, "Player", "Staff");
        (await ScalarAsync<string>($"""
            SELECT string_agg(a.action, ',' ORDER BY a.at, a.action) FROM access.staff_actions a JOIN access.staff s ON s.id = a.staff_id WHERE s.phone = '{phone}'
            """)).ShouldBe("Added,Added,Removed,Removed,Added");
    }

    [Fact]
    public async Task The_log_should_refuse_changes()
    {
        await AddAsync(_arena, TestSecrets.NewPhone());

        foreach (var sql in new[] { "UPDATE access.staff_actions SET at = now()", "DELETE FROM access.staff_actions", "TRUNCATE access.staff_actions" })
        {
            await using var command = _postgres.DataSource.CreateCommand(sql);
            (await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync())).SqlState.ShouldBe("23001");
        }
    }

    // ---- races ----

    [Fact]
    public async Task The_same_person_added_many_times_at_once_should_be_there_once()
    {
        var phone = TestSecrets.NewPhone();

        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => AddAsync(_arena, phone)));

        answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(9);
        (await ItemsAsync()).ShouldHaveSingleItem();
        await WaitForRolesAsync(phone, "Player", "Staff");
    }

    [Fact]
    public async Task The_role_should_follow_the_last_change_however_the_events_arrive_in_10_rounds()
    {
        var phones = Enumerable.Range(0, 10).Select(_ => TestSecrets.NewPhone()).ToList();
        await Task.WhenAll(phones.Select(async (phone, i) =>
        {
            var id = (await JsonOf(await AddAsync(_arena, phone))).GetProperty("id").GetGuid();
            await RemoveAsync(id);
            if (i % 2 == 0)
            {
                await AddAsync(_arena, phone);
            }
        }));

        for (var i = 0; i < phones.Count; i++)
        {
            await WaitForEventsAsync(phones[i]);
            await WaitForRolesAsync(phones[i], i % 2 == 0 ? ["Player", "Staff"] : ["Player"]);
        }
    }

    // ---- helpers ----

    private Task<HttpResponseMessage> AddAsync(
        ComplexCard complex, string phone, string name = "Vüqar", string role = "Scanner", string? token = null) =>
        SendAsync(HttpMethod.Post, StaffUrl, token ?? _owner.Access, new { complexId = complex.Id, phone, name, role });

    private Task<HttpResponseMessage> RemoveAsync(Guid id, string? token = null) =>
        SendAsync(HttpMethod.Delete, $"{StaffUrl}/{id}", token ?? _owner.Access);

    private async Task<List<JsonElement>> ItemsAsync(string? token = null) =>
        [.. (await JsonOf(await SendAsync(HttpMethod.Get, StaffUrl, token ?? _owner.Access))).GetProperty("items").EnumerateArray()];

    private async Task<(Guid Id, string Access)> OwnerAsync(params ComplexCard[] complexes)
    {
        var phone = TestSecrets.NewPhone();
        var id = (await SignInAsync(phone)).Id;
        await using var command = _postgres.DataSource.CreateCommand($"INSERT INTO identity.user_roles (user_id, role) VALUES ('{id}', 'Owner')");
        await command.ExecuteNonQueryAsync();
        _api.Fields.Owned[id] = [.. complexes];
        return (id, (await SignInAsync(phone)).Access);
    }

    private async Task<(Guid Id, string Access, string[] Roles)> SignInAsync(string phone)
    {
        (await _client.PostAsJsonAsync("/api/v1/auth/otp", new { phone })).IsSuccessStatusCode.ShouldBeTrue();
        var session = await JsonOf(await _client.PostAsJsonAsync(
            "/api/v1/auth/otp/verify", new { phone, code = _api.Sms.CodeFor(phone), client = "mobile" }));
        var user = session.GetProperty("user");
        return (user.GetProperty("id").GetGuid(), Text(session, "accessToken"),
            [.. user.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!)]);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return _client.SendAsync(request);
    }

    private async Task WaitForRolesAsync(string phone, params string[] roles)
    {
        var last = string.Empty;
        for (var i = 0; i < 400; i++)
        {
            last = await ScalarAsync<string>($"""
                SELECT coalesce(string_agg(r.role, ',' ORDER BY r.role), '') FROM identity.users u JOIN identity.user_roles r ON r.user_id = u.id WHERE u.phone = '{phone}'
                """);
            if (last == string.Join(',', roles))
            {
                return;
            }

            await Task.Delay(25);
        }

        last.ShouldBe(string.Join(',', roles), phone);
    }

    /// <summary>Until no event about this number is waiting: afterwards the role does not change any more.</summary>
    private async Task WaitForEventsAsync(string phone)
    {
        for (var i = 0; i < 400; i++)
        {
            if (await ScalarAsync<long>($"""
                    SELECT count(*) FROM wolverine.wolverine_incoming_envelopes
                    WHERE status <> 'Handled' AND position('{phone[1..]}'::bytea in body) > 0
                    """) == 0)
            {
                return;
            }

            await Task.Delay(25);
        }
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static string Text(JsonElement json, string property) => json.GetProperty(property).ToString();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string> CodeOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
}
