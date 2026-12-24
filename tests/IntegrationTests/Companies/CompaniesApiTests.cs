using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Companies.Contracts;
using Identity;
using IntegrationTests.Bookings;
using IntegrationTests.Fields;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Companies;

/// <summary>HTTP contract of docs/api/companies.yaml over the real Api, real JWTs, the real database and a real S3 storage.</summary>
[Collection(PostgresCollection.Name)]
public sealed class CompaniesApiTests : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private const string Auth = "/api/v1/auth";
    private const string Mine = "/api/v1/company-applications/mine";
    private const string Document = Mine + "/documents/Registration";
    private const string Admin = "/api/v1/admin/company-applications";
    private const string Why = "Checked by the test";

    private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, .. new byte[100]];

    private readonly PostgresFixture _postgres;
    private readonly FilesFixture _files;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;
    private readonly string _adminPhone = TestSecrets.NewPhone();
    private Session _admin = null!;

    public CompaniesApiTests(PostgresFixture postgres, FilesFixture files)
    {
        _postgres = postgres;
        _files = files;
        _factory = new ApiFactory(postgres, new Dictionary<string, string?>(files.Settings)
        {
            ["RateLimiting:AuthCodesPerIpPerMinute"] = "100000",
            ["RateLimiting:AuthVerifiesPerIpPerMinute"] = "100000",
            ["Identity:AdminPhones:0"] = _adminPhone,
        }, realAuth: true, clock: _clock);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
    }

    public async Task InitializeAsync() => _admin = await SignInAsync(_adminPhone);

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- the whole path ----

    [Fact]
    public async Task An_approved_application_should_make_a_company_and_its_HR()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        var form = NewForm();
        var id = await SubmittedAsync(hr, form);

        (await PostAsync($"{Admin}/{id}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var card = await JsonOf(await GetAsync($"{Admin}/{id}", _admin.Access));
        card.GetProperty("status").GetString().ShouldBe("Approved");
        card.GetProperty("decision").GetProperty("approved").GetBoolean().ShouldBeTrue();
        var companyId = card.GetProperty("companyId").GetGuid();
        (await ScalarAsync("SELECT name || '|' || voen || '|' || email_domain FROM companies.companies WHERE id = @id", companyId))
            .ShouldBe($"Test MMC|{form.Voen}|{form.EmailDomain}");
        (await ScalarAsync("SELECT user_id FROM companies.company_hr WHERE company_id = @id", companyId)).ShouldBe(hr.Id);
        (await ScalarAsync("SELECT action FROM companies.admin_actions WHERE company_id = @id", companyId)).ShouldBe("ApplicationApproved");

        // The role comes with the event, and the old access token ends with it.
        await UntilAsync(async () => (await GetAsync($"{Auth}/me", hr.Access)).StatusCode == HttpStatusCode.Unauthorized);
        var refreshed = await JsonOf(await _client.PostAsJsonAsync($"{Auth}/refresh", new { refreshToken = hr.Refresh }));
        refreshed.GetProperty("user").GetProperty("roles").EnumerateArray().Select(r => r.GetString())
            .ShouldBe([Roles.CompanyHr, Roles.Player], ignoreOrder: true);

        // One company per user: there is no second application.
        var again = refreshed.GetProperty("accessToken").GetString()!;
        (await CodeOf(await SendAsync(HttpMethod.Put, Mine, again, NewForm()))).ShouldBe("Companies.ApplicationLocked");
    }

    [Fact]
    public async Task A_rejected_application_should_be_corrected_and_sent_again_under_its_number()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        var form = NewForm();
        var id = await SubmittedAsync(hr, form);
        var number = (await MyAsync(hr)).GetProperty("number").GetInt64();
        number.ShouldBeGreaterThan(30_000);

        (await CodeOf(await RejectAsync(id, reason: "Rude"))).ShouldBe("Validation.Reason");
        (await CodeOf(await RejectAsync(id, message: " "))).ShouldBe("Validation.Message");
        (await RejectAsync(id, "Domain", "The domain is not yours")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var rejected = await MyAsync(hr);
        rejected.GetProperty("status").GetString().ShouldBe("Rejected");
        rejected.GetProperty("decision").GetProperty("reason").GetString().ShouldBe("Domain");
        rejected.GetProperty("decision").GetProperty("message").GetString().ShouldBe("The domain is not yours");
        (await ScalarAsync("SELECT count(*) FROM companies.companies WHERE application_id = @id", id)).ShouldBe(0L);

        var corrected = form with { EmailDomain = NewForm().EmailDomain };
        (await PutFormAsync(hr, corrected)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SubmitAsync(hr)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var again = await MyAsync(hr);
        again.GetProperty("id").GetGuid().ShouldBe(id);
        again.GetProperty("number").GetInt64().ShouldBe(number);
        again.GetProperty("status").GetString().ShouldBe("Submitted");
        again.GetProperty("form").GetProperty("emailDomain").GetString().ShouldBe(corrected.EmailDomain);
        (await PostAsync($"{Admin}/{id}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_admin_list_should_show_waiting_applications_first_and_no_drafts()
    {
        var before = (await ListAsync()).GetProperty("waitingTotal").GetInt32();
        var first = await SignInAsync(TestSecrets.NewPhone());
        var second = await SignInAsync(TestSecrets.NewPhone());
        var third = await SignInAsync(TestSecrets.NewPhone());
        var draft = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(draft, NewForm());
        var draftId = (await MyAsync(draft)).GetProperty("id").GetGuid();
        (await GetAsync($"{Admin}/{draftId}", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PostAsync($"{Admin}/{draftId}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await RejectAsync(draftId)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Rejected and sent again before the last one: its old decision must not move it.
        var again = await SubmittedAsync(first, NewForm());
        await RejectAsync(again);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var older = await SubmittedAsync(await SignInAsync(TestSecrets.NewPhone()), NewForm());
        await PostAsync($"{Admin}/{older}/approve", _admin.Access);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var approved = await SubmittedAsync(second, NewForm());
        await PostAsync($"{Admin}/{approved}/approve", _admin.Access);
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await SubmitAsync(first)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var waiting = await SubmittedAsync(third, NewForm());

        var list = await ListAsync();
        Guid[] ours = [again, older, approved, waiting, draftId];
        IdsOf(list).Where(ours.Contains).ShouldBe([again, waiting, approved, older]);
        list.GetProperty("waitingTotal").GetInt32().ShouldBe(before + 2);

        var decided = await ListAsync("&status=Approved");
        IdsOf(decided)[0].ShouldBe(approved, "the newest decision is first");
        IdsOf(decided).ShouldNotContain(waiting);
        decided.GetProperty("waitingTotal").GetInt32().ShouldBe(before + 2);
        (await CodeOf(await GetAsync($"{Admin}?status=Draft", _admin.Access))).ShouldBe("Validation.Status");
        (await CodeOf(await GetAsync($"{Admin}?page=0", _admin.Access))).ShouldBe("Validation.Page");
    }

    // ---- form ----

    [Fact]
    public async Task A_draft_may_be_empty_but_not_wrong()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        (await CodeOf(await GetAsync(Mine, hr.Access))).ShouldBe("Companies.ApplicationNotFound");
        (await CodeOf(await UploadAsync(hr, Pdf))).ShouldBe("Companies.ApplicationNotFound");
        (await CodeOf(await SubmitAsync(hr))).ShouldBe("Companies.ApplicationNotFound");
        (await SendAsync(HttpMethod.Put, Mine, hr.Access, new { })).StatusCode.ShouldBe(HttpStatusCode.OK);

        (object Form, string Code)[] wrong =
        [
            (new { voen = "123" }, "Validation.Voen"),
            (new { emailDomain = "test" }, "Validation.EmailDomain"),
            (new { emailDomain = "Gmail.com" }, "Validation.EmailDomain"),
            (new { contactPhone = "0500000001" }, "Validation.ContactPhone"),
            (new { contactEmail = "hr" }, "Validation.ContactEmail"),
        ];
        foreach (var (form, code) in wrong)
        {
            var response = await SendAsync(HttpMethod.Put, Mine, hr.Access, form);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, code);
            (await CodeOf(response)).ShouldBe(code);
        }
    }

    [Fact]
    public async Task Submitting_should_need_everything_filled_and_the_document()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        await SendAsync(HttpMethod.Put, Mine, hr.Access, new { companyName = "Test MMC" });

        var incomplete = await JsonOf(await SubmitAsync(hr));
        incomplete.GetProperty("code").GetString().ShouldBe("Companies.ApplicationIncomplete");
        incomplete.GetProperty("missing").EnumerateArray().Select(m => m.GetString()).ShouldBe(
            ["voen", "emailDomain", "contactName", "contactPhone", "contactEmail", "Registration"]);

        // In review nothing changes.
        await SubmittedAsync(hr, NewForm());
        (await CodeOf(await SubmitAsync(hr))).ShouldBe("Companies.ApplicationLocked");
        (await CodeOf(await PutFormAsync(hr, NewForm()))).ShouldBe("Companies.ApplicationLocked");
        (await CodeOf(await UploadAsync(hr, Pdf))).ShouldBe("Companies.ApplicationLocked");
        (await CodeOf(await SendAsync(HttpMethod.Delete, Document, hr.Access))).ShouldBe("Companies.ApplicationLocked");
    }

    [Fact]
    public async Task Parallel_first_saves_should_start_one_draft()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PutFormAsync(hr, NewForm())));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        (await ScalarAsync("SELECT count(*) FROM companies.applications WHERE applicant_id = @id", hr.Id)).ShouldBe(1L);
    }

    // ---- the document ----

    [Fact]
    public async Task The_document_should_be_for_the_applicant_and_after_the_submission_for_the_admin()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        var stranger = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(hr, NewForm());
        var file = await JsonOf(await UploadAsync(hr, Pdf, "şəhadətnamə.pdf", "text/html"));
        file.GetProperty("contentType").GetString().ShouldBe("application/pdf");
        file.GetProperty("name").GetString().ShouldBe("şəhadətnamə.pdf");
        file.GetProperty("kind").GetString().ShouldBe("Registration");
        var id = (await MyAsync(hr)).GetProperty("id").GetGuid();
        var url = $"/api/v1/company-applications/{id}/files/{file.GetProperty("id").GetGuid()}";

        var mine = await GetAsync(url, hr.Access);
        mine.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await mine.Content.ReadAsByteArrayAsync()).ShouldBe(Pdf);
        mine.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        mine.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        mine.Headers.CacheControl!.NoStore.ShouldBeTrue();

        (await GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(await GetAsync(url, stranger.Access))).ShouldBe("Companies.FileNotFound");
        (await GetAsync(url, _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await SubmitAsync(hr)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(url, _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(url, stranger.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wrong_types_and_sizes_should_be_refused_and_leave_nothing()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(hr, NewForm());
        var id = (await MyAsync(hr)).GetProperty("id").GetGuid();
        byte[] exact = [.. Pdf, .. new byte[(10 * 1024 * 1024) - Pdf.Length]];

        (await CodeOf(await UploadAsync(hr, "<script>"u8.ToArray(), "a.pdf", "application/pdf"))).ShouldBe("Companies.FileTypeNotAllowed");
        (await CodeOf(await UploadAsync(hr, [0xFF, 0xD8, 0xFF, 0xE0]))).ShouldBe("Companies.FileTypeNotAllowed");
        (await CodeOf(await UploadAsync(hr, []))).ShouldBe("Companies.FileTypeNotAllowed");
        (await CodeOf(await UploadAsync(hr, [.. exact, 0]))).ShouldBe("Companies.FileTooLarge");
        (await CodeOf(await UploadAsync(hr, Pdf, kind: "Lease"))).ShouldBe("Validation.Kind");
        (await CodeOf(await UploadAsync(hr, Pdf, kind: "0"))).ShouldBe("Validation.Kind");
        (await _files.KeysAsync($"company-applications/{id}/")).ShouldBeEmpty();

        (await UploadAsync(hr, exact)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Replaced_and_removed_files_should_leave_the_storage()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(hr, NewForm());
        var prefix = $"company-applications/{(await MyAsync(hr)).GetProperty("id").GetGuid()}/";

        await UploadAsync(hr, Pdf);
        var second = (await JsonOf(await UploadAsync(hr, Pdf))).GetProperty("id").GetGuid();
        (await _files.KeysAsync(prefix)).ShouldBe([$"{prefix}{second}"]);

        (await SendAsync(HttpMethod.Delete, Document, hr.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Delete, Document, hr.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _files.KeysAsync(prefix)).ShouldBeEmpty();
        (await MyAsync(hr)).GetProperty("documents").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task When_the_row_cannot_be_saved_the_file_should_be_removed()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(hr, NewForm());
        var id = (await MyAsync(hr)).GetProperty("id").GetGuid();
        await ExecuteAsync("ALTER TABLE companies.application_files ADD CONSTRAINT ck_test CHECK (name <> 'refuse.pdf')");
        try
        {
            (await UploadAsync(hr, Pdf, "refuse.pdf")).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE companies.application_files DROP CONSTRAINT ck_test");
        }

        (await _files.KeysAsync($"company-applications/{id}/")).ShouldBeEmpty();
        (await MyAsync(hr)).GetProperty("documents").GetArrayLength().ShouldBe(0);
    }

    // ---- decisions ----

    [Fact]
    public async Task Of_parallel_decisions_exactly_one_should_win()
    {
        var hr = await SignInAsync(TestSecrets.NewPhone());
        var id = await SubmittedAsync(hr, NewForm());

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            i % 2 == 0 ? PostAsync($"{Admin}/{id}/approve", _admin.Access) : RejectAsync(id)));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        foreach (var lost in responses.Where(r => r.StatusCode != HttpStatusCode.NoContent))
        {
            (await CodeOf(lost)).ShouldBe("Companies.ApplicationNotSubmitted");
        }

        var approved = (await MyAsync(hr)).GetProperty("status").GetString() == "Approved";
        (await ScalarAsync("SELECT count(*) FROM companies.companies WHERE application_id = @id", id)).ShouldBe(approved ? 1L : 0L);
        (await ScalarAsync("SELECT count(*) FROM companies.admin_actions WHERE application_id = @id", id)).ShouldBe(1L);
    }

    [Theory]
    [InlineData(true, "Companies.VoenTaken")]
    [InlineData(false, "Companies.DomainTaken")]
    public async Task Of_two_applications_for_one_company_only_one_should_be_approved(bool sameVoen, string code)
    {
        var form = NewForm();
        var twin = sameVoen ? NewForm() with { Voen = form.Voen } : NewForm() with { EmailDomain = form.EmailDomain.ToUpperInvariant() };
        var users = new[] { await SignInAsync(TestSecrets.NewPhone()), await SignInAsync(TestSecrets.NewPhone()) };
        Guid[] ids = [await SubmittedAsync(users[0], form), await SubmittedAsync(users[1], twin)];

        var responses = await Task.WhenAll(ids.Select(id => PostAsync($"{Admin}/{id}/approve", _admin.Access)));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        var loser = Array.FindIndex(responses, r => r.StatusCode != HttpStatusCode.NoContent);
        responses[loser].StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(responses[loser])).ShouldBe(code);
        (await ScalarAsync("SELECT count(*) FROM companies.admin_actions WHERE application_id = @id", ids[loser])).ShouldBe(0L);

        // It still waits; after the rejection the applicant hears it at once.
        (await MyAsync(users[loser])).GetProperty("status").GetString().ShouldBe("Submitted");
        (await RejectAsync(ids[loser])).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CodeOf(await SubmitAsync(users[loser]))).ShouldBe(code);
        (await MyAsync(users[loser])).GetProperty("status").GetString().ShouldBe("Rejected");
    }

    [Fact]
    public async Task A_repeated_event_should_not_give_the_role_back()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());
        var message = new CompanyApplicationApprovedV1(
            Guid.NewGuid(), _clock.GetUtcNow(), 3, Guid.NewGuid(), 30_481, user.Id, Guid.NewGuid(), _admin.Id);
        var scopes = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        const string roles = "SELECT count(*) FROM identity.user_roles WHERE user_id = @id AND role = 'CompanyHr'";

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            IdentityModule.HandleCompanyApplicationApprovedAsync(scopes, message, CancellationToken.None)));
        (await ScalarAsync(roles, user.Id)).ShouldBe(1L);
        (await ScalarAsync("SELECT reason FROM identity.admin_actions WHERE user_id = @id", user.Id))
            .ShouldBe("Company application C-30481 approved");

        (await PostAsync($"/api/v1/admin/users/{user.Id}/roles/CompanyHr/revoke", _admin.Access, new { reason = Why }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await IdentityModule.HandleCompanyApplicationApprovedAsync(scopes, message, CancellationToken.None);
        (await ScalarAsync(roles, user.Id)).ShouldBe(0L);
    }

    [Theory]
    [InlineData("GET", Admin)]
    [InlineData("GET", Admin + "/{id}")]
    [InlineData("POST", Admin + "/{id}/approve")]
    [InlineData("POST", Admin + "/{id}/reject")]
    public async Task Only_an_admin_should_get_in(string method, string route)
    {
        var player = await SignInAsync(TestSecrets.NewPhone());
        var url = route.Replace("{id}", Guid.NewGuid().ToString());
        var body = method == "POST" ? new { reason = "Other", message = Why } : null;

        (await SendAsync(new HttpMethod(method), url, token: null, body)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(new HttpMethod(method), url, player.Access, body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("UPDATE companies.admin_actions SET reason = 'other'")]
    [InlineData("DELETE FROM companies.admin_actions")]
    [InlineData("TRUNCATE companies.admin_actions")]
    public async Task The_database_should_refuse_to_change_the_log(string sql) =>
        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(sql))).Message.ShouldContain("append-only");

    // ---- helpers ----

    private sealed record Session(Guid Id, string Access, string Refresh);

    private sealed record Form(
        string CompanyName, string Voen, string EmailDomain, string ContactName, string ContactPhone, string ContactEmail);

    /// <summary>VÖEN and domain are unique in the shared database, so every form has its own.</summary>
    private static Form NewForm()
    {
        var domain = $"t{Guid.NewGuid():N}.example";
        return new Form(" Test MMC ", Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(), domain, "Test HR", "+994500000001", $"hr@{domain}");
    }

    private async Task<Guid> SubmittedAsync(Session hr, Form form)
    {
        (await PutFormAsync(hr, form)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UploadAsync(hr, Pdf)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var response = await SubmitAsync(hr);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await JsonOf(response)).GetProperty("id").GetGuid();
    }

    private async Task<Session> SignInAsync(string phone)
    {
        (await _client.PostAsJsonAsync($"{Auth}/otp", new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var response = await _client.PostAsJsonAsync(
            $"{Auth}/otp/verify", new { phone, code = _factory.Sms.CodeFor(phone), client = "mobile" });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await JsonOf(response);
        return new Session(
            body.GetProperty("user").GetProperty("id").GetGuid(),
            body.GetProperty("accessToken").GetString()!,
            body.GetProperty("refreshToken").GetString()!);
    }

    private Task<HttpResponseMessage> PutFormAsync(Session hr, Form form) => SendAsync(HttpMethod.Put, Mine, hr.Access, form);

    private Task<HttpResponseMessage> SubmitAsync(Session hr) => PostAsync($"{Mine}/submit", hr.Access);

    private Task<HttpResponseMessage> RejectAsync(Guid id, string reason = "Other", string message = Why) =>
        PostAsync($"{Admin}/{id}/reject", _admin.Access, new { reason, message });

    private async Task<HttpResponseMessage> UploadAsync(
        Session hr, byte[] content, string name = "scan", string type = "application/octet-stream", string kind = "Registration")
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue(type);
        var request = new HttpRequestMessage(HttpMethod.Put, $"{Mine}/documents/{kind}")
        {
            Content = new MultipartFormDataContent { { part, "file", name } },
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", hr.Access);
        return await _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> GetAsync(string url, string? token = null) => SendAsync(HttpMethod.Get, url, token);

    private Task<HttpResponseMessage> PostAsync(string url, string token, object? body = null) =>
        SendAsync(HttpMethod.Post, url, token, body);

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return _client.SendAsync(request);
    }

    private async Task<JsonElement> MyAsync(Session hr) => await JsonOf(await GetAsync(Mine, hr.Access));

    private async Task<JsonElement> ListAsync(string filter = "") =>
        await JsonOf(await GetAsync($"{Admin}?pageSize=100{filter}", _admin.Access));

    private static Guid[] IdsOf(JsonElement list) =>
        [.. list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())];

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!await condition())
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "it did not happen in 15 seconds");
            await Task.Delay(50);
        }
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql, Guid id)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync();
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> CodeOf(HttpResponseMessage response) =>
        (await JsonOf(response)).GetProperty("code").GetString();
}
