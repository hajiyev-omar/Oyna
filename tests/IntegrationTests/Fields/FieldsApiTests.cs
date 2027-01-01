using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Fields.Contracts;
using Identity;
using IntegrationTests.Bookings;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Fields;

/// <summary>HTTP contract of docs/api/fields.yaml over the real Api, real JWTs, the real database and a real S3 storage.</summary>
[Collection(PostgresCollection.Name)]
public sealed class FieldsApiTests : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private const string Auth = "/api/v1/auth";
    private const string Mine = "/api/v1/field-applications/mine";
    private const string Admin = "/api/v1/admin/field-applications";
    private const string Complexes = "/api/v1/admin/complexes";
    private const string Why = "Checked by the test";

    private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, .. new byte[100]];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[100]];

    private readonly PostgresFixture _postgres;
    private readonly FilesFixture _files;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;
    private readonly string _adminPhone = TestSecrets.NewPhone();
    private Session _admin = null!;

    public FieldsApiTests(PostgresFixture postgres, FilesFixture files)
    {
        _postgres = postgres;
        _files = files;
        _factory = new ApiFactory(postgres, new Dictionary<string, string?>(files.Settings)
        {
            ["RateLimiting:AuthCodesPerIpPerMinute"] = "100000",
            ["RateLimiting:AuthVerifiesPerIpPerMinute"] = "100000",
            ["Identity:AdminPhones:0"] = _adminPhone,
        }, realAuth: true, clock: _clock, realFields: true);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
    }

    public async Task InitializeAsync() => _admin = await SignInAsync(_adminPhone);

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- the whole path ----

    [Fact]
    public async Task An_approved_application_should_make_an_owner_and_fields_that_can_be_booked()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var id = await SubmittedAsync(owner);

        (await PostAsync($"{Admin}/{id}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var card = await JsonOf(await GetAsync($"{Admin}/{id}", _admin.Access));
        card.GetProperty("status").GetString().ShouldBe("Approved");
        card.GetProperty("decision").GetProperty("approved").GetBoolean().ShouldBeTrue();
        var complexId = card.GetProperty("complexId").GetGuid();
        (await LogOfAsync(complexId)).ShouldBe(["ApplicationApproved"]);

        // The role comes with the event, and the old access token ends with it.
        await UntilAsync(async () => (await GetAsync($"{Auth}/me", owner.Access)).StatusCode == HttpStatusCode.Unauthorized);
        var refreshed = await JsonOf(await _client.PostAsJsonAsync($"{Auth}/refresh", new { refreshToken = owner.Refresh }));
        refreshed.GetProperty("user").GetProperty("roles").EnumerateArray().Select(r => r.GetString())
            .ShouldBe([Roles.Owner, Roles.Player], ignoreOrder: true);

        var fieldId = await FieldOfAsync(complexId);
        var field = await JsonOf(await GetAsync($"/api/v1/fields/{fieldId}"));
        field.GetProperty("timeZone").GetString().ShouldBe("Asia/Baku");
        field.GetProperty("field").GetProperty("priceFromMinor").GetInt64().ShouldBe(6000);
        field.GetProperty("field").GetProperty("complex").GetProperty("latitude").GetDouble().ShouldBe(40.3893, 1e-6);
        field.GetProperty("field").GetProperty("complex").GetProperty("longitude").GetDouble().ShouldBe(49.8076, 1e-6);
        var week = field.GetProperty("week").EnumerateArray().ToArray();
        week.Length.ShouldBe(7);
        week[0].GetProperty("day").GetString().ShouldBe("Monday");
        (week[0].GetProperty("opensAt").GetString(), week[0].GetProperty("closesAt").GetString()).ShouldBe(("10:00", "02:00"));

        var player = await SignInAsync(TestSecrets.NewPhone());
        var hold = await HoldAsync(player, fieldId, Evening, hours: 2);
        hold.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await JsonOf(hold)).GetProperty("priceMinor").GetInt64().ShouldBe(12000);
    }

    [Fact]
    public async Task A_rejected_application_should_be_corrected_and_sent_again_under_its_number()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var id = await SubmittedAsync(owner);
        var number = (await MyAsync(owner)).GetProperty("number").GetInt64();
        number.ShouldBeGreaterThan(20_000);

        (await CodeOf(await PostAsync($"{Admin}/{id}/reject", _admin.Access, new { reason = "Rude", message = Why }))).ShouldBe("Validation.Reason");
        (await CodeOf(await PostAsync($"{Admin}/{id}/reject", _admin.Access, new { reason = "Documents", message = " " }))).ShouldBe("Validation.Message");
        (await PostAsync($"{Admin}/{id}/reject", _admin.Access, new { reason = "Documents", message = "The lease is over" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var rejected = await MyAsync(owner);
        rejected.GetProperty("status").GetString().ShouldBe("Rejected");
        rejected.GetProperty("decision").GetProperty("reason").GetString().ShouldBe("Documents");
        rejected.GetProperty("decision").GetProperty("message").GetString().ShouldBe("The lease is over");

        (await UploadAsync(owner, "documents/Lease", Pdf)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SubmitAsync(owner)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var again = await MyAsync(owner);
        again.GetProperty("id").GetGuid().ShouldBe(id);
        again.GetProperty("number").GetInt64().ShouldBe(number);
        again.GetProperty("status").GetString().ShouldBe("Submitted");
        (await PostAsync($"{Admin}/{id}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The next draft is another application.
        (await PutFormAsync(owner, Form())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await MyAsync(owner)).GetProperty("id").GetGuid().ShouldNotBe(id);
    }

    /// <summary>"Kompleks əlavə et" of O-07 is the application again.</summary>
    [Fact]
    public async Task An_owner_should_get_another_complex_by_another_application()
    {
        var applicant = await SignInAsync(TestSecrets.NewPhone());
        var first = await ApprovedAsync(await SubmittedAsync(applicant));
        await UntilAsync(async () => (await GetAsync($"{Auth}/me", applicant.Access)).StatusCode == HttpStatusCode.Unauthorized);
        var refreshed = await JsonOf(await _client.PostAsJsonAsync($"{Auth}/refresh", new { refreshToken = applicant.Refresh }));
        var owner = applicant with { Access = refreshed.GetProperty("accessToken").GetString()! };

        var second = await ApprovedAsync(await SubmittedAsync(owner));

        (await JsonOf(await GetAsync("/api/v1/owner/complexes", owner.Access))).GetProperty("items").EnumerateArray()
            .Select(c => c.GetProperty("id").GetGuid()).ShouldBe([first, second], ignoreOrder: true);
    }

    [Fact]
    public async Task The_admin_lists_should_show_new_and_decided_applications_but_no_drafts()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, Form());
        var draft = (await MyAsync(owner)).GetProperty("id").GetGuid();
        (await GetAsync($"{Admin}/{draft}", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PostAsync($"{Admin}/{draft}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var id = await SubmittedAsync(owner);
        id.ShouldBe(draft);
        var item = (await ItemsAsync($"{Admin}?tab=New&pageSize=100")).Single(i => i.GetProperty("id").GetGuid() == id);
        item.GetProperty("documentCount").GetInt32().ShouldBe(3);
        item.GetProperty("fieldCount").GetInt32().ShouldBe(1);
        item.GetProperty("companyName").GetString().ShouldBe("Test MMC");

        _clock.Advance(TimeSpan.FromHours(2));
        _admin = await SignInAsync(_adminPhone);
        await PostAsync($"{Admin}/{id}/reject", _admin.Access, new { reason = "Other", message = Why });
        (await ItemsAsync($"{Admin}?tab=New&pageSize=100")).ShouldNotContain(i => i.GetProperty("id").GetGuid() == id);
        var archive = await JsonOf(await GetAsync($"{Admin}?tab=Archive&pageSize=100", _admin.Access));
        archive.GetProperty("items")[0].GetProperty("id").GetGuid().ShouldBe(id);
        archive.GetProperty("averageReviewHours").GetDouble().ShouldBeGreaterThan(0);
        (await CodeOf(await GetAsync($"{Admin}?tab=Old", _admin.Access))).ShouldBe("Validation.Tab");
    }

    // ---- form ----

    [Fact]
    public async Task A_draft_may_be_empty_but_not_wrong()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        (await CodeOf(await GetAsync(Mine, owner.Access))).ShouldBe("Fields.ApplicationNotFound");
        (await CodeOf(await UploadAsync(owner, "photos", Jpeg))).ShouldBe("Fields.ApplicationNotFound");
        (await PutFormAsync(owner, new { })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var field = new { name = "№1", format = "5x5", surface = "Parquet", indoor = true, pricePerHourMinor = 6000 };
        (object Form, string Code)[] wrong =
        [
            (new { voen = "123" }, "Validation.Voen"),
            (new { latitude = 40.0 }, "Validation.Longitude"),
            (new { latitude = 10.0, longitude = 49.0 }, "Validation.Latitude"),
            (new { opensAt = "08:15" }, "Validation.OpensAt"),
            (new { opensAt = "10:00", closesAt = "09:00" }, "Validation.ClosesAt"),
            (new { amenities = new[] { "Pool" } }, "Validation.Amenities"),
            (new { fields = Enumerable.Repeat(field, 21) }, "Validation.Fields"),
            (new { fields = new object[] { field, new { name = "", field.format, field.surface, field.pricePerHourMinor } } }, "Validation.Fields[1].Name"),
            (new { fields = new[] { new { field.name, field.format, field.surface, pricePerHourMinor = 5550 } } }, "Validation.Fields[0].PricePerHourMinor"),
        ];
        foreach (var (form, code) in wrong)
        {
            var response = await PutFormAsync(owner, form);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, code);
            (await CodeOf(response)).ShouldBe(code);
        }
    }

    [Fact]
    public async Task Submitting_should_need_the_consent_everything_filled_and_all_documents()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, new { companyName = "Test MMC" });
        await UploadAsync(owner, "documents/Registration", Pdf);

        (await CodeOf(await PostAsync($"{Mine}/submit", owner.Access, new { contractAccepted = false }))).ShouldBe("Validation.ContractAccepted");
        var incomplete = await JsonOf(await SubmitAsync(owner));
        incomplete.GetProperty("code").GetString().ShouldBe("Fields.ApplicationIncomplete");
        incomplete.GetProperty("missing").EnumerateArray().Select(m => m.GetString()).ShouldBe(
            ["voen", "directorName", "complexName", "address", "district", "latitude", "longitude", "opensAt", "closesAt",
                "fields", "DirectorId", "Lease", "photos"]);

        await SubmittedAsync(owner);
        (await MyAsync(owner)).GetProperty("contractAcceptedAt").GetDateTimeOffset()
            .ShouldBe(_clock.GetUtcNow(), TimeSpan.FromMilliseconds(1));

        // In review nothing changes.
        (await CodeOf(await SubmitAsync(owner))).ShouldBe("Fields.ApplicationLocked");
        (await CodeOf(await PutFormAsync(owner, Form()))).ShouldBe("Fields.ApplicationLocked");
        (await CodeOf(await UploadAsync(owner, "photos", Jpeg))).ShouldBe("Fields.ApplicationLocked");
        (await CodeOf(await SendAsync(HttpMethod.Delete, $"{Mine}/documents/Lease", owner.Access))).ShouldBe("Fields.ApplicationLocked");
    }

    [Fact]
    public async Task Parallel_first_saves_should_start_one_draft()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PutFormAsync(owner, Form())));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        (await ScalarAsync("SELECT count(*) FROM fields.applications WHERE applicant_id = @id", owner.Id)).ShouldBe(1L);
    }

    // ---- files ----

    [Fact]
    public async Task Documents_should_be_for_the_applicant_and_after_the_submission_for_the_admin()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var stranger = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, Form());
        var file = await JsonOf(await UploadAsync(owner, "documents/Lease", Pdf, "müqavilə.pdf", "text/html"));
        file.GetProperty("contentType").GetString().ShouldBe("application/pdf");
        file.GetProperty("name").GetString().ShouldBe("müqavilə.pdf");
        var id = (await MyAsync(owner)).GetProperty("id").GetGuid();
        var url = $"/api/v1/field-applications/{id}/files/{file.GetProperty("id").GetGuid()}";

        var mine = await GetAsync(url, owner.Access);
        mine.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await mine.Content.ReadAsByteArrayAsync()).ShouldBe(Pdf);
        mine.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        mine.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        mine.Headers.CacheControl!.NoStore.ShouldBeTrue();

        (await GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(await GetAsync(url, stranger.Access))).ShouldBe("Fields.FileNotFound");
        (await GetAsync(url, _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await SubmittedAsync(owner, keepLease: true);
        (await GetAsync(url, _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(url, stranger.Access)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // The storage itself answers nobody without the key.
        using var anonymous = new HttpClient();
        var key = (await _files.KeysAsync($"applications/{id}/")).First();
        (await anonymous.GetAsync($"{_files.BucketUrl}/{key}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Photos_should_become_public_with_the_approval_and_vanish_with_the_hiding()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var id = await SubmittedAsync(owner);
        var fileId = (await MyAsync(owner)).GetProperty("photos")[0].GetProperty("id").GetGuid();
        (await GetAsync($"/api/v1/fields/photos/{fileId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var complexId = await ApprovedAsync(id);
        var field = await JsonOf(await GetAsync($"/api/v1/fields/{await FieldOfAsync(complexId)}"));
        var photoId = field.GetProperty("field").GetProperty("photoIds")[0].GetGuid();

        var photo = await GetAsync($"/api/v1/fields/photos/{photoId}");
        photo.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await photo.Content.ReadAsByteArrayAsync()).ShouldBe(Jpeg);

        await PostAsync($"{Complexes}/{complexId}/hide", _admin.Access, new { reason = Why });
        (await CodeOf(await GetAsync($"/api/v1/fields/photos/{photoId}"))).ShouldBe("Fields.FileNotFound");
    }

    [Fact]
    public async Task Wrong_types_and_sizes_should_be_refused_and_leave_nothing()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, Form());
        var id = (await MyAsync(owner)).GetProperty("id").GetGuid();
        byte[] exact = [.. Pdf, .. new byte[(10 * 1024 * 1024) - Pdf.Length]];

        (await CodeOf(await UploadAsync(owner, "documents/Lease", "<script>"u8.ToArray(), "a.pdf", "application/pdf"))).ShouldBe("Fields.FileTypeNotAllowed");
        (await CodeOf(await UploadAsync(owner, "documents/Lease", []))).ShouldBe("Fields.FileTypeNotAllowed");
        (await CodeOf(await UploadAsync(owner, "photos", Pdf))).ShouldBe("Fields.FileTypeNotAllowed");
        (await CodeOf(await UploadAsync(owner, "documents/Lease", [.. exact, 0]))).ShouldBe("Fields.FileTooLarge");
        (await CodeOf(await UploadAsync(owner, "documents/Photo", Jpeg))).ShouldBe("Validation.Kind");
        (await CodeOf(await UploadAsync(owner, "documents/2", Pdf))).ShouldBe("Validation.Kind");
        (await _files.KeysAsync($"applications/{id}/")).ShouldBeEmpty();

        (await UploadAsync(owner, "documents/Lease", exact)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Replaced_and_removed_files_should_leave_the_storage()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, Form());
        var id = (await MyAsync(owner)).GetProperty("id").GetGuid();
        var prefix = $"applications/{id}/";

        await UploadAsync(owner, "documents/Lease", Pdf);
        var second = (await JsonOf(await UploadAsync(owner, "documents/Lease", Pdf))).GetProperty("id").GetGuid();
        (await _files.KeysAsync(prefix)).ShouldBe([$"{prefix}{second}"]);

        var photo = (await JsonOf(await UploadAsync(owner, "photos", Jpeg))).GetProperty("id").GetGuid();
        (await SendAsync(HttpMethod.Delete, $"{Mine}/photos/{second}", owner.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _files.KeysAsync(prefix)).Length.ShouldBe(2, "a document is not removed by the photo route");
        (await SendAsync(HttpMethod.Delete, $"{Mine}/photos/{photo}", owner.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Delete, $"{Mine}/documents/Lease", owner.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Delete, $"{Mine}/documents/Lease", owner.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await _files.KeysAsync(prefix)).ShouldBeEmpty();
    }

    [Fact]
    public async Task When_the_row_cannot_be_saved_the_file_should_be_removed()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, Form());
        var id = (await MyAsync(owner)).GetProperty("id").GetGuid();
        await ExecuteAsync("ALTER TABLE fields.application_files ADD CONSTRAINT ck_test CHECK (name <> 'refuse.pdf')");
        try
        {
            (await UploadAsync(owner, "documents/Lease", Pdf, "refuse.pdf")).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE fields.application_files DROP CONSTRAINT ck_test");
        }

        (await _files.KeysAsync($"applications/{id}/")).ShouldBeEmpty();
        (await MyAsync(owner)).GetProperty("documents").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Parallel_uploads_should_not_pass_the_limit_of_photos()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        await PutFormAsync(owner, Form());
        var id = (await MyAsync(owner)).GetProperty("id").GetGuid();

        var responses = await Task.WhenAll(Enumerable.Range(0, 14).Select(_ => UploadAsync(owner, "photos", Jpeg)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(10);
        var refused = responses.Where(r => r.StatusCode != HttpStatusCode.Created).ToArray();
        foreach (var response in refused)
        {
            (await CodeOf(response)).ShouldBe("Fields.TooManyPhotos");
        }

        (await _files.KeysAsync($"applications/{id}/")).Length.ShouldBe(10);
    }

    // ---- decisions ----

    [Fact]
    public async Task Of_parallel_decisions_exactly_one_should_win()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var id = await SubmittedAsync(owner);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => i % 2 == 0
            ? PostAsync($"{Admin}/{id}/approve", _admin.Access)
            : PostAsync($"{Admin}/{id}/reject", _admin.Access, new { reason = "Other", message = Why })));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        foreach (var lost in responses.Where(r => r.StatusCode != HttpStatusCode.NoContent))
        {
            (await CodeOf(lost)).ShouldBe("Fields.ApplicationNotSubmitted");
        }

        var approved = (await MyAsync(owner)).GetProperty("status").GetString() == "Approved";
        (await ScalarAsync("SELECT count(*) FROM fields.complexes WHERE application_id = @id", id)).ShouldBe(approved ? 1L : 0L);
        (await ScalarAsync("SELECT count(*) FROM fields.admin_actions WHERE application_id = @id", id)).ShouldBe(1L);
    }

    [Fact]
    public async Task A_repeated_event_should_not_give_the_role_back()
    {
        var user = await SignInAsync(TestSecrets.NewPhone());
        var message = new FieldApplicationApprovedV1(
            Guid.NewGuid(), _clock.GetUtcNow(), 3, Guid.NewGuid(), 20_481, user.Id, Guid.NewGuid(), _admin.Id);
        var scopes = _factory.Services.GetRequiredService<IServiceScopeFactory>();
        const string owners = "SELECT count(*) FROM identity.user_roles WHERE user_id = @id AND role = 'Owner'";

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            IdentityModule.HandleFieldApplicationApprovedAsync(scopes, message, CancellationToken.None)));
        (await ScalarAsync(owners, user.Id)).ShouldBe(1L);
        (await ScalarAsync("SELECT reason FROM identity.admin_actions WHERE user_id = @id", user.Id))
            .ShouldBe("Field application P-20481 approved");

        (await PostAsync($"/api/v1/admin/users/{user.Id}/roles/Owner/revoke", _admin.Access, new { reason = Why }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await IdentityModule.HandleFieldApplicationApprovedAsync(scopes, message, CancellationToken.None);
        (await ScalarAsync(owners, user.Id)).ShouldBe(0L);
    }

    [Theory]
    [InlineData("GET", Admin)]
    [InlineData("GET", Admin + "/{id}")]
    [InlineData("POST", Admin + "/{id}/approve")]
    [InlineData("POST", Admin + "/{id}/reject")]
    [InlineData("GET", Complexes)]
    [InlineData("POST", Complexes + "/{id}/hide")]
    [InlineData("POST", Complexes + "/{id}/show")]
    public async Task Only_an_admin_should_get_in(string method, string route)
    {
        var player = await SignInAsync(TestSecrets.NewPhone());
        var url = route.Replace("{id}", Guid.NewGuid().ToString());
        var body = method == "POST" ? new { reason = "Other", message = Why } : null;

        (await SendAsync(new HttpMethod(method), url, token: null, body)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(new HttpMethod(method), url, player.Access, body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- hiding ----

    [Fact]
    public async Task A_hidden_complex_should_not_be_seen_or_booked_until_its_term_ends()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var complexId = await ApprovedAsync(await SubmittedAsync(owner));
        var fieldId = await FieldOfAsync(complexId);
        var player = await SignInAsync(TestSecrets.NewPhone());
        (await HoldAsync(player, fieldId, Evening)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await CodeOf(await PostAsync($"{Complexes}/{complexId}/hide", _admin.Access, new { reason = "" }))).ShouldBe("Validation.Reason");
        (await CodeOf(await PostAsync($"{Complexes}/{complexId}/hide", _admin.Access, new { reason = Why, days = 0 }))).ShouldBe("Validation.Days");
        (await CodeOf(await PostAsync($"{Complexes}/{Guid.NewGuid()}/hide", _admin.Access, new { reason = Why }))).ShouldBe("Fields.ComplexNotFound");
        (await PostAsync($"{Complexes}/{complexId}/hide", _admin.Access, new { reason = Why, days = 7 })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await CodeOf(await GetAsync($"/api/v1/fields/{fieldId}"))).ShouldBe("Fields.FieldNotFound");
        (await ItemsAsync("/api/v1/fields?pageSize=100")).ShouldNotContain(i => i.GetProperty("id").GetGuid() == fieldId);
        var other = await SignInAsync(TestSecrets.NewPhone());
        (await HoldAsync(other, fieldId, Evening.AddHours(2))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ScalarAsync("SELECT count(*) FROM bookings.bookings WHERE field_id = @id", fieldId)).ShouldBe(1L);
        (await StatusOfAsync(complexId)).ShouldBe("Hidden");

        _clock.Advance(TimeSpan.FromDays(7));
        _admin = await SignInAsync(_adminPhone);
        (await GetAsync($"/api/v1/fields/{fieldId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StatusOfAsync(complexId)).ShouldBe("Active");

        // Without a term, until an admin shows it.
        await PostAsync($"{Complexes}/{complexId}/hide", _admin.Access, new { reason = Why });
        (await GetAsync($"/api/v1/fields/{fieldId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await PostAsync($"{Complexes}/{complexId}/show", _admin.Access, new { reason = Why });
        (await GetAsync($"/api/v1/fields/{fieldId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LogOfAsync(complexId)).ShouldBe(["ApplicationApproved", "ComplexHidden", "ComplexHidden", "ComplexShown"]);
    }

    [Fact]
    public async Task Complexes_should_be_found_by_a_part_of_the_name_taken_literally()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var name = $"Arena 100%_{Guid.NewGuid():N}";
        var complexId = await ApprovedAsync(await SubmittedAsync(owner, name));

        async Task<JsonElement> Search(string text) =>
            await JsonOf(await GetAsync($"{Complexes}?search={Uri.EscapeDataString(text)}", _admin.Access));
        var found = await Search(name[6..].ToUpperInvariant());
        found.GetProperty("total").GetInt32().ShouldBe(1);
        found.GetProperty("fieldTotal").GetInt32().ShouldBe(1);
        found.GetProperty("items")[0].GetProperty("id").GetGuid().ShouldBe(complexId);
        (await Search(name.Replace('%', '_'))).GetProperty("total").GetInt32().ShouldBe(0);
        (await CodeOf(await GetAsync($"{Complexes}?status=Gone", _admin.Access))).ShouldBe("Validation.Status");
    }

    [Theory]
    [InlineData("UPDATE fields.admin_actions SET reason = 'other'")]
    [InlineData("DELETE FROM fields.admin_actions")]
    [InlineData("TRUNCATE fields.admin_actions")]
    public async Task The_database_should_refuse_to_change_the_log(string sql) =>
        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(sql))).Message.ShouldContain("append-only");

    [Fact]
    public async Task The_database_should_refuse_overlapping_prices()
    {
        var owner = await SignInAsync(TestSecrets.NewPhone());
        var fieldId = await FieldOfAsync(await ApprovedAsync(await SubmittedAsync(owner)));

        var error = await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(
            $"INSERT INTO fields.hour_prices VALUES ('{fieldId}', 'Monday', 1200, 1260, 9000)"));
        error.ConstraintName.ShouldBe("ex_hour_prices_no_overlap");
    }

    // ---- helpers ----

    private sealed record Session(Guid Id, string Access, string Refresh);

    /// <summary>20:00 in Baku the day after tomorrow.</summary>
    private DateTimeOffset Evening => new(_clock.GetUtcNow().ToOffset(TimeSpan.FromHours(4)).Date.AddDays(2).AddHours(20), TimeSpan.FromHours(4));

    private static object Form(string name = "Test Arena") => new
    {
        companyName = " Test MMC ",
        voen = "1400000001",
        directorName = "Test Director",
        complexName = name,
        address = "Test küç. 1",
        district = "Yasamal",
        latitude = 40.3893,
        longitude = 49.8076,
        amenities = new[] { "Shower", "Parking" },
        opensAt = "10:00",
        closesAt = "02:00",
        fields = new[] { new { name = "№1", format = "5x5", surface = "ArtificialGrass", indoor = true, lengthMeters = 40, widthMeters = 20, pricePerHourMinor = 6000 } },
    };

    private async Task<Guid> SubmittedAsync(Session owner, string name = "Test Arena", bool keepLease = false)
    {
        (await PutFormAsync(owner, Form(name))).StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var kind in keepLease ? new[] { "Registration", "DirectorId" } : ["Registration", "DirectorId", "Lease"])
        {
            (await UploadAsync(owner, $"documents/{kind}", Pdf)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await UploadAsync(owner, "photos", Jpeg)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var response = await SubmitAsync(owner);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await JsonOf(response)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> ApprovedAsync(Guid id)
    {
        (await PostAsync($"{Admin}/{id}/approve", _admin.Access)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return (await JsonOf(await GetAsync($"{Admin}/{id}", _admin.Access))).GetProperty("complexId").GetGuid();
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

    private Task<HttpResponseMessage> HoldAsync(Session player, Guid fieldId, DateTimeOffset start, int hours = 1) =>
        PostAsync("/api/v1/bookings/holds", player.Access,
            new { requestId = Guid.NewGuid(), fieldId, startsAt = start, endsAt = start.AddHours(hours) });

    private Task<HttpResponseMessage> PutFormAsync(Session owner, object form) => SendAsync(HttpMethod.Put, Mine, owner.Access, form);

    private Task<HttpResponseMessage> SubmitAsync(Session owner) =>
        PostAsync($"{Mine}/submit", owner.Access, new { contractAccepted = true });

    private async Task<HttpResponseMessage> UploadAsync(
        Session owner, string path, byte[] content, string name = "scan", string type = "application/octet-stream")
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue(type);
        var request = new HttpRequestMessage(path == "photos" ? HttpMethod.Post : HttpMethod.Put, $"{Mine}/{path}")
        {
            Content = new MultipartFormDataContent { { part, "file", name } },
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner.Access);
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

    private async Task<JsonElement> MyAsync(Session owner) => await JsonOf(await GetAsync(Mine, owner.Access));

    private async Task<JsonElement[]> ItemsAsync(string url) =>
        [.. (await JsonOf(await GetAsync(url, _admin.Access))).GetProperty("items").EnumerateArray()];

    private async Task<string?> StatusOfAsync(Guid complexId) =>
        (await ItemsAsync($"{Complexes}?pageSize=100")).Single(c => c.GetProperty("id").GetGuid() == complexId)
        .GetProperty("status").GetString();

    private async Task<Guid> FieldOfAsync(Guid complexId) =>
        (Guid)(await ScalarAsync("SELECT id FROM fields.fields WHERE complex_id = @id", complexId))!;

    private async Task<string[]> LogOfAsync(Guid complexId) =>
        (string[])(await ScalarAsync("SELECT array_agg(action ORDER BY at, ctid) FROM fields.admin_actions WHERE complex_id = @id", complexId))!;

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
