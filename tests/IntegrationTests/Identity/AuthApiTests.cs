using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Bookings;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace IntegrationTests.Identity;

/// <summary>HTTP contract of docs/api/auth.yaml over the real Api, real JWT validation and the real database.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthApiTests : IAsyncLifetime
{
    private const string Otp = "/api/v1/auth/otp";
    private const string Verify = "/api/v1/auth/otp/verify";
    private const string Refresh = "/api/v1/auth/refresh";
    private const string Logout = "/api/v1/auth/logout";
    private const string Me = "/api/v1/auth/me";

    // Every test shares one IP (TestServer has none), so the per-IP limits are lifted here and tested separately.
    private static readonly Dictionary<string, string?> NoIpLimits = new()
    {
        ["RateLimiting:AuthCodesPerIpPerMinute"] = "100000",
        ["RateLimiting:AuthVerifiesPerIpPerMinute"] = "100000",
    };

    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public AuthApiTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _factory = new ApiFactory(postgres, NoIpLimits, realAuth: true, clock: _clock);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- sign-in ----

    [Fact]
    public async Task Mobile_sign_in_should_return_both_tokens_in_the_body_and_create_a_player()
    {
        var phone = TestSecrets.NewPhone();

        var sent = await _client.PostAsJsonAsync(Otp, new { phone });
        sent.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var sentBody = await JsonOf(sent);
        sentBody.GetProperty("expiresInSeconds").GetInt32().ShouldBe(300);
        sentBody.GetProperty("resendInSeconds").GetInt32().ShouldBe(60);

        var response = await VerifyAsync(phone, _factory.Sms.CodeFor(phone), "mobile");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var session = await JsonOf(response);
        session.GetProperty("refreshToken").GetString().ShouldNotBeNullOrEmpty();
        session.GetProperty("isNewUser").GetBoolean().ShouldBeTrue();
        session.GetProperty("user").GetProperty("phone").GetString().ShouldBe(phone);
        RolesOf(session).ShouldBe([Roles.Player]);
        session.GetProperty("accessTokenExpiresAt").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow().AddMinutes(15), TimeSpan.FromSeconds(1));
        session.GetProperty("refreshTokenExpiresAt").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow().AddDays(30), TimeSpan.FromSeconds(1));

        var me = await GetMeAsync(session.GetProperty("accessToken").GetString()!);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(me)).GetProperty("id").GetGuid().ShouldBe(session.GetProperty("user").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Web_sign_in_should_set_the_refresh_cookie_and_keep_the_token_out_of_the_body()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });

        var response = await VerifyAsync(phone, _factory.Sms.CodeFor(phone), "web");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).TryGetProperty("refreshToken", out _).ShouldBeFalse();
        var cookie = response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        cookie.ShouldStartWith("oyna_refresh=");
        cookie.ShouldContain("httponly");
        cookie.ShouldContain("secure");
        cookie.ShouldContain("samesite=strict");
        cookie.ShouldContain("path=/api/v1/auth");
    }

    [Fact]
    public async Task A_second_sign_in_with_the_same_number_should_find_the_same_user()
    {
        var phone = TestSecrets.NewPhone();
        var first = await SignInAsync(phone);
        _clock.Advance(TimeSpan.FromSeconds(61));

        var second = await SignInAsync(phone);

        second.GetProperty("isNewUser").GetBoolean().ShouldBeFalse();
        second.GetProperty("user").GetProperty("id").GetGuid().ShouldBe(first.GetProperty("user").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task The_admin_number_from_configuration_should_get_the_Admin_role_in_the_body_and_the_token()
    {
        var session = await SignInAsync(TestSecrets.AdminPhone);

        RolesOf(session).ShouldBe([Roles.Admin, Roles.Player]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.GetProperty("accessToken").GetString());
        jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value).Order().ShouldBe([Roles.Admin, Roles.Player]);
    }

    [Fact]
    public async Task A_malformed_number_should_get_Validation_Phone()
    {
        var response = await _client.PostAsJsonAsync(Otp, new { phone = "0501234567" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("Validation.Phone");
    }

    // ---- code attempts and limits ----

    [Fact]
    public async Task Five_wrong_codes_should_burn_the_code_so_even_the_right_one_is_refused()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var right = _factory.Sms.CodeFor(phone);
        var wrong = Wrong(right);

        for (var left = 4; left >= 1; left--)
        {
            var response = await VerifyAsync(phone, wrong);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            var problem = await JsonOf(response);
            problem.GetProperty("code").GetString().ShouldBe("Identity.InvalidCode");
            problem.GetProperty("attemptsLeft").GetInt32().ShouldBe(left);
        }

        var fifth = await VerifyAsync(phone, wrong);
        fifth.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(fifth)).ShouldBe("Identity.TooManyAttempts");

        var rightButLate = await VerifyAsync(phone, right);
        rightButLate.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(rightButLate)).ShouldBe("Identity.TooManyAttempts");
    }

    [Fact]
    public async Task Twenty_parallel_wrong_guesses_should_count_exactly_five_attempts()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var wrong = Wrong(_factory.Sms.CodeFor(phone));

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => VerifyAsync(phone, wrong)));

        responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest).ShouldBe(4);
        responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests).ShouldBe(16);
        (await ScalarAsync("SELECT attempts FROM identity.otp_codes WHERE phone = @p", phone)).ShouldBe(5);
    }

    [Fact]
    public async Task An_expired_code_should_get_CodeExpired()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        _clock.Advance(TimeSpan.FromMinutes(5));

        var response = await VerifyAsync(phone, _factory.Sms.CodeFor(phone));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(response)).ShouldBe("Identity.CodeExpired");
    }

    [Fact]
    public async Task A_code_should_work_once()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var code = _factory.Sms.CodeFor(phone);
        (await VerifyAsync(phone, code)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var again = await VerifyAsync(phone, code);

        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(again)).ShouldBe("Identity.CodeExpired");
    }

    [Fact]
    public async Task A_new_code_should_replace_the_previous_one()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var old = _factory.Sms.CodeFor(phone);
        _clock.Advance(TimeSpan.FromSeconds(60));
        await _client.PostAsJsonAsync(Otp, new { phone });
        var fresh = _factory.Sms.CodeFor(phone);

        if (old != fresh)
        {
            (await CodeOf(await VerifyAsync(phone, old))).ShouldBe("Identity.InvalidCode");
        }

        (await VerifyAsync(phone, fresh)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_second_request_within_60_seconds_should_get_429_with_Retry_After()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        _clock.Advance(TimeSpan.FromSeconds(20));

        var early = await _client.PostAsJsonAsync(Otp, new { phone });

        early.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(early)).ShouldBe("Identity.TooManyRequests");
        early.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(40));

        _clock.Advance(TimeSpan.FromSeconds(40));
        (await _client.PostAsJsonAsync(Otp, new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task The_sixth_code_within_an_hour_should_be_refused()
    {
        var phone = TestSecrets.NewPhone();
        for (var i = 0; i < 5; i++)
        {
            (await _client.PostAsJsonAsync(Otp, new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
            _clock.Advance(TimeSpan.FromSeconds(61));
        }

        var sixth = await _client.PostAsJsonAsync(Otp, new { phone });

        sixth.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(sixth)).ShouldBe("Identity.TooManyRequests");
        sixth.Headers.RetryAfter!.Delta!.Value.ShouldBeGreaterThan(TimeSpan.FromMinutes(50));
    }

    [Fact]
    public async Task Ten_wrong_codes_in_an_hour_should_lock_the_number_across_codes()
    {
        var phone = TestSecrets.NewPhone();
        for (var round = 0; round < 2; round++)
        {
            await _client.PostAsJsonAsync(Otp, new { phone });
            var wrong = Wrong(_factory.Sms.CodeFor(phone));
            for (var i = 0; i < 5; i++)
            {
                await VerifyAsync(phone, wrong);
            }

            _clock.Advance(TimeSpan.FromSeconds(61));
        }

        var request = await _client.PostAsJsonAsync(Otp, new { phone });
        request.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(request)).ShouldBe("Identity.TooManyRequests");

        var verify = await VerifyAsync(phone, "000000");
        verify.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(verify)).ShouldBe("Identity.TooManyAttempts");
    }

    [Fact]
    public async Task The_per_IP_limit_should_answer_with_the_contract_problem_and_Retry_After()
    {
        await using var limited = new ApiFactory(_postgres, new() { ["RateLimiting:AuthCodesPerIpPerMinute"] = "2" }, realAuth: true);
        var client = limited.CreateClient();

        (await client.PostAsJsonAsync(Otp, new { phone = TestSecrets.NewPhone() })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await client.PostAsJsonAsync(Otp, new { phone = TestSecrets.NewPhone() })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var third = await client.PostAsJsonAsync(Otp, new { phone = TestSecrets.NewPhone() });

        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await CodeOf(third)).ShouldBe("Identity.TooManyRequests");
        third.Headers.RetryAfter.ShouldNotBeNull();
    }

    // ---- refresh tokens ----

    [Fact]
    public async Task Refresh_should_rotate_and_a_reused_token_should_revoke_the_whole_session()
    {
        var first = (await SignInAsync(TestSecrets.NewPhone())).GetProperty("refreshToken").GetString()!;

        var rotated = await _client.PostAsJsonAsync(Refresh, new { refreshToken = first });
        rotated.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = (await JsonOf(rotated)).GetProperty("refreshToken").GetString()!;
        second.ShouldNotBe(first);

        var reused = await _client.PostAsJsonAsync(Refresh, new { refreshToken = first });
        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(reused)).ShouldBe("Identity.InvalidRefreshToken");

        // The legitimate holder of the newest token is signed out too: someone else had a copy.
        (await _client.PostAsJsonAsync(Refresh, new { refreshToken = second })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ten_parallel_refreshes_with_one_token_should_let_exactly_one_through()
    {
        var token = (await SignInAsync(TestSecrets.NewPhone())).GetProperty("refreshToken").GetString()!;

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => _client.PostAsJsonAsync(Refresh, new { refreshToken = token })));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(9);
        var winner = (await JsonOf(responses.Single(r => r.StatusCode == HttpStatusCode.OK))).GetProperty("refreshToken").GetString();
        (await _client.PostAsJsonAsync(Refresh, new { refreshToken = winner })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Web_refresh_should_need_the_csrf_header_and_rotate_the_cookie()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var signIn = await VerifyAsync(phone, _factory.Sms.CodeFor(phone), "web");
        var cookie = CookieOf(signIn);

        var withoutHeader = new HttpRequestMessage(HttpMethod.Post, Refresh);
        withoutHeader.Headers.Add("Cookie", cookie);
        var refused = await _client.SendAsync(withoutHeader);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(refused)).ShouldBe("Identity.MissingCsrfHeader");

        var response = await _client.SendAsync(WebRequest(Refresh, cookie));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).TryGetProperty("refreshToken", out _).ShouldBeFalse();
        CookieOf(response).ShouldNotBe(cookie);
    }

    [Fact]
    public async Task Logout_should_end_the_session()
    {
        var token = (await SignInAsync(TestSecrets.NewPhone())).GetProperty("refreshToken").GetString()!;

        (await _client.PostAsJsonAsync(Logout, new { refreshToken = token })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await _client.PostAsJsonAsync(Refresh, new { refreshToken = token })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Web_logout_should_clear_the_cookie()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var cookie = CookieOf(await VerifyAsync(phone, _factory.Sms.CodeFor(phone), "web"));

        var response = await _client.SendAsync(WebRequest(Logout, cookie));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.GetValues("Set-Cookie").Single().ShouldContain("expires=Thu, 01 Jan 1970");
        (await _client.SendAsync(WebRequest(Refresh, cookie))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_blocked_user_should_not_sign_in_or_refresh()
    {
        var phone = TestSecrets.NewPhone();
        var token = (await SignInAsync(phone)).GetProperty("refreshToken").GetString()!;
        await ExecuteAsync("UPDATE identity.users SET status = 'Blocked' WHERE phone = @p", phone);
        _clock.Advance(TimeSpan.FromSeconds(61));

        (await _client.PostAsJsonAsync(Otp, new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);   // no hint
        var signIn = await VerifyAsync(phone, _factory.Sms.CodeFor(phone));
        signIn.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeOf(signIn)).ShouldBe("Identity.UserBlocked");

        var refresh = await _client.PostAsJsonAsync(Refresh, new { refreshToken = token });
        refresh.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _client.PostAsJsonAsync(Refresh, new { refreshToken = token })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- access token ----

    [Fact]
    public async Task The_access_token_should_stop_working_after_15_minutes()
    {
        var access = (await SignInAsync(TestSecrets.NewPhone())).GetProperty("accessToken").GetString()!;
        (await GetMeAsync(access)).StatusCode.ShouldBe(HttpStatusCode.OK);

        _clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(31));   // past the 30 s skew

        (await GetMeAsync(access)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_should_be_refused()
    {
        var access = (await SignInAsync(TestSecrets.NewPhone())).GetProperty("accessToken").GetString()!;
        var parts = access.Split('.');
        var forged = $"{parts[0]}.{parts[1]}.{new string('A', parts[2].Length)}";

        (await GetMeAsync(forged)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- storage ----

    [Fact]
    public async Task The_database_should_keep_only_hashes_of_codes_and_refresh_tokens()
    {
        var phone = TestSecrets.NewPhone();
        await _client.PostAsJsonAsync(Otp, new { phone });
        var code = _factory.Sms.CodeFor(phone);
        var token = (await JsonOf(await VerifyAsync(phone, code))).GetProperty("refreshToken").GetString()!;

        (await ScalarAsync(
            "SELECT count(*) FROM identity.otp_codes WHERE phone = @p AND position(convert_to(@s, 'UTF8') in code_hash) > 0",
            phone, code)).ShouldBe(0L);
        (await ScalarAsync(
            "SELECT count(*) FROM identity.refresh_tokens WHERE token_hash = convert_to(@s, 'UTF8')",
            phone, token)).ShouldBe(0L);
        (await ScalarAsync(
            "SELECT count(*) FROM identity.refresh_tokens WHERE token_hash = sha256(convert_to(@s, 'UTF8'))",
            phone, token)).ShouldBe(1L);
    }

    // ---- CORS ----

    [Fact]
    public async Task A_preflight_from_the_web_origin_should_allow_credentials_and_the_csrf_header()
    {
        var preflight = new HttpRequestMessage(HttpMethod.Options, Refresh);
        preflight.Headers.Add("Origin", TestSecrets.WebOrigin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type,x-requested-with");

        var response = await _client.SendAsync(preflight);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").Single().ShouldBe(TestSecrets.WebOrigin);
        response.Headers.GetValues("Access-Control-Allow-Credentials").Single().ShouldBe("true");
        var allowed = string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers")).ToLowerInvariant();
        allowed.ShouldContain("x-requested-with");
        allowed.ShouldContain("content-type");
    }

    [Fact]
    public async Task A_preflight_from_another_origin_should_get_no_CORS_headers()
    {
        var preflight = new HttpRequestMessage(HttpMethod.Options, Refresh);
        preflight.Headers.Add("Origin", "https://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await _client.SendAsync(preflight);

        response.Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
        response.Headers.Contains("Access-Control-Allow-Credentials").ShouldBeFalse();
    }

    // ---- helpers ----

    private async Task<JsonElement> SignInAsync(string phone)
    {
        (await _client.PostAsJsonAsync(Otp, new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var response = await VerifyAsync(phone, _factory.Sms.CodeFor(phone));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await JsonOf(response);
    }

    private Task<HttpResponseMessage> VerifyAsync(string phone, string code, string client = "mobile") =>
        _client.PostAsJsonAsync(Verify, new { phone, code, client });

    private Task<HttpResponseMessage> GetMeAsync(string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, Me);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return _client.SendAsync(request);
    }

    private static HttpRequestMessage WebRequest(string url, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Cookie", cookie);
        request.Headers.Add("X-Requested-With", "oyna-web");
        return request;
    }

    /// <summary><c>oyna_refresh=value</c> from Set-Cookie. Sent by hand: HttpClient drops Secure cookies over http.</summary>
    private static string CookieOf(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

    private static string Wrong(string code) => code == "000000" ? "111111" : "000000";

    private static string[] RolesOf(JsonElement session) =>
        session.GetProperty("user").GetProperty("roles").EnumerateArray().Select(r => r.GetString()!).ToArray();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> CodeOf(HttpResponseMessage response) =>
        (await JsonOf(response)).GetProperty("code").GetString();

    private async Task<object?> ScalarAsync(string sql, string phone, string? value = null)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("p", phone);
        if (value is not null)
        {
            command.Parameters.AddWithValue("s", value);
        }

        return await command.ExecuteScalarAsync();
    }

    private async Task ExecuteAsync(string sql, string phone)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("p", phone);
        await command.ExecuteNonQueryAsync();
    }
}
