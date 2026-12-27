using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Common.Text;
using IntegrationTests.Api;
using IntegrationTests.Bookings;
using IntegrationTests.Fields;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;

namespace IntegrationTests.Players;

/// <summary>HTTP contract of docs/api/players.yaml over the real Api, the real database and a real S3 storage.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PlayersApiTests : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private const string Me = "/api/v1/players/me";
    private const string Friends = "/api/v1/friends";
    private const string Rating = "/api/v1/players/rating";

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[100]];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[100]];

    private readonly PostgresFixture _postgres;
    private readonly FilesFixture _files;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly ApiFactory _factory;

    public PlayersApiTests(PostgresFixture postgres, FilesFixture files)
    {
        _postgres = postgres;
        _files = files;
        _factory = new ApiFactory(postgres, new Dictionary<string, string?>(files.Settings)
        {
            ["RateLimiting:FriendRequestsPerMinute"] = "15",
        }, clock: _clock);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- profile ----

    [Fact]
    public async Task A_profile_should_be_created_once_and_changed()
    {
        var player = NewUser();
        (await CodeOf(await player.Http.GetAsync(Me), HttpStatusCode.NotFound)).ShouldBe("Players.ProfileNotFound");
        (await CodeOf(await PutProfileAsync(player, "Ömər"), HttpStatusCode.NotFound)).ShouldBe("Players.ProfileNotFound");

        var created = await CreateAsync(player, " Ömər  A. ");
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var profile = await JsonOf(created);
        profile.GetProperty("id").GetGuid().ShouldBe(player.Id);
        profile.GetProperty("name").GetString().ShouldBe("Ömər A.");
        profile.GetProperty("photoUpdatedAt").ValueKind.ShouldBe(JsonValueKind.Null);
        ShouldBeNew(profile);

        (await CreateAsync(player, "Ömər A.")).StatusCode.ShouldBe(HttpStatusCode.OK);
        // Another experience is no conflict: the answer would tell the first one. It also changes nothing.
        (await CreateAsync(player, "Ömər A.", experience: "Club")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CodeOf(await CreateAsync(player, "Other"), HttpStatusCode.Conflict)).ShouldBe("Players.ProfileExists");
        (await ScalarAsync("SELECT experience || rating FROM players.players WHERE id = @id", player.Id)).ShouldBe("Regular1200");

        (await JsonOf(await PutProfileAsync(player, "Əli", "Goalkeeper", "Nəsimi"))).GetProperty("position").GetString().ShouldBe("Goalkeeper");
        var changed = await JsonOf(await player.Http.GetAsync(Me));
        (changed.GetProperty("name").GetString(), changed.GetProperty("district").GetString()).ShouldBe(("Əli", "Nəsimi"));
        (await CodeOf(await PutProfileAsync(player, "Əli", district: "Gəncə"), HttpStatusCode.BadRequest)).ShouldBe("Validation.District");
        (await CodeOf(await CreateAsync(NewUser(), "Əli", experience: "3"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Experience");
        (await _factory.ClientFor(null).GetAsync(Me)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Parallel_creations_should_make_one_profile_with_one_start()
    {
        var player = NewUser();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => CreateAsync(player, "Əli")));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(9);
        (await ScalarAsync("SELECT count(*) FROM players.rating_changes WHERE player_id = @id", player.Id)).ShouldBe(1L);
    }

    // ---- photo ----

    [Fact]
    public async Task The_photo_should_be_for_the_player_and_admins_and_replace_the_old_one()
    {
        var player = NewUser();
        (await CodeOf(await UploadAsync(player, Jpeg), HttpStatusCode.NotFound)).ShouldBe("Players.ProfileNotFound");
        await CreateAsync(player, "Əli");
        (await CodeOf(await player.Http.GetAsync($"{Me}/photo"), HttpStatusCode.NotFound)).ShouldBe("Players.PhotoNotFound");

        (await JsonOf(await UploadAsync(player, Png))).GetProperty("photoUpdatedAt").ValueKind.ShouldBe(JsonValueKind.String);
        (await UploadAsync(player, Jpeg)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _files.KeysAsync($"players/{player.Id}/")).Length.ShouldBe(1);
        (await ScalarAsync("SELECT selfie_status FROM players.players WHERE id = @id", player.Id)).ShouldBe("ManualReview");

        var mine = await player.Http.GetAsync($"{Me}/photo");
        (await mine.Content.ReadAsByteArrayAsync()).ShouldBe(Jpeg);
        mine.Content.Headers.ContentType!.MediaType.ShouldBe("image/jpeg");
        mine.Headers.CacheControl!.NoStore.ShouldBeTrue();
        mine.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);

        var url = $"/api/v1/admin/players/{player.Id}/photo";
        (await _factory.ClientFor(null).GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await player.Http.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _factory.ClientFor(Guid.NewGuid(), Roles.Player, Roles.Staff).GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var admin = _factory.ClientFor(Guid.NewGuid(), Roles.Admin);
        (await (await admin.GetAsync(url)).Content.ReadAsByteArrayAsync()).ShouldBe(Jpeg);
        (await admin.GetAsync($"/api/v1/admin/players/{Guid.NewGuid()}/photo")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wrong_photos_and_failed_saves_should_leave_nothing()
    {
        var player = NewUser();
        await CreateAsync(player, "Əli");
        byte[] exact = [.. Jpeg, .. new byte[(10 * 1024 * 1024) - Jpeg.Length]];

        (await CodeOf(await UploadAsync(player, "%PDF-1.7"u8.ToArray()), HttpStatusCode.BadRequest)).ShouldBe("Players.PhotoTypeNotAllowed");
        (await CodeOf(await UploadAsync(player, "<svg>"u8.ToArray()), HttpStatusCode.BadRequest)).ShouldBe("Players.PhotoTypeNotAllowed");
        (await CodeOf(await UploadAsync(player, [.. exact, 0]), HttpStatusCode.BadRequest)).ShouldBe("Players.PhotoTooLarge");

        await ExecuteAsync("ALTER TABLE players.players ADD CONSTRAINT ck_test CHECK (photo_key IS NULL) NOT VALID");
        try
        {
            (await UploadAsync(player, Jpeg)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE players.players DROP CONSTRAINT ck_test");
        }

        (await _files.KeysAsync($"players/{player.Id}/")).ShouldBeEmpty();
        (await UploadAsync(player, exact)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Parallel_photos_and_a_new_name_should_leave_one_photo_and_the_name()
    {
        var player = NewUser();
        await CreateAsync(player, "Əli");

        var uploads = Enumerable.Range(0, 6).Select(_ => UploadAsync(player, Jpeg));
        var responses = await Task.WhenAll([.. uploads, PutProfileAsync(player, "Vəli")]);

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        var key = (await _files.KeysAsync($"players/{player.Id}/")).ShouldHaveSingleItem();
        (await ScalarAsync("SELECT name || photo_key FROM players.players WHERE id = @id", player.Id)).ShouldBe($"Vəli{key}");
    }

    // ---- rating ----

    [Fact]
    public async Task The_rating_list_should_page_without_gaps_also_with_equal_ratings()
    {
        var ours = new List<Player>();
        foreach (var rating in new[] { 1500, 1700, 1500, 1500, 1600 })
        {
            ours.Add(await NewPlayerAsync("Rated", "Pirallahı", rating));
        }

        var fresh = await NewPlayerAsync("Fresh", "Pirallahı");
        var elsewhere = await NewPlayerAsync("Elsewhere", "Səbail", 1650);

        var rows = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var page = await JsonOf(await ours[0].Http.GetAsync(
                $"{Rating}?district={Uri.EscapeDataString("Pirallahı")}&pageSize=2{(cursor is null ? "" : $"&cursor={cursor}")}"));
            rows.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
            page.GetProperty("me").GetProperty("rating").GetInt32().ShouldBe(1500);
        }
        while (cursor is not null);

        rows.Select(r => r.GetProperty("place").GetInt32()).ShouldBe(Enumerable.Range(1, rows.Count));
        var ratings = rows.Select(r => r.GetProperty("rating").GetInt32()).ToList();
        ratings.ShouldBe(ratings.OrderDescending());
        var ids = rows.Select(r => r.GetProperty("id").GetGuid()).ToList();
        ids.Distinct().Count().ShouldBe(ids.Count);
        ours.ShouldAllBe(p => ids.Contains(p.Id));
        ids.ShouldNotContain(fresh.Id);
        ids.ShouldNotContain(elsewhere.Id);

        // My place is the one in the list, and only in a list that has me.
        foreach (var player in ours)
        {
            var me = (await JsonOf(await player.Http.GetAsync($"{Rating}?district={Uri.EscapeDataString("Pirallahı")}"))).GetProperty("me");
            me.GetProperty("place").GetInt32().ShouldBe(ids.IndexOf(player.Id) + 1);
        }

        var other = (await JsonOf(await elsewhere.Http.GetAsync($"{Rating}?district={Uri.EscapeDataString("Pirallahı")}"))).GetProperty("me");
        other.GetProperty("place").ValueKind.ShouldBe(JsonValueKind.Null);
        other.GetProperty("rating").GetInt32().ShouldBe(1650);
        (await JsonOf(await NewUser().Http.GetAsync(Rating))).GetProperty("me").ValueKind.ShouldBe(JsonValueKind.Null);
        var newMe = (await JsonOf(await fresh.Http.GetAsync(Rating))).GetProperty("me");
        ShouldBeNew(newMe);
        newMe.GetProperty("place").ValueKind.ShouldBe(JsonValueKind.Null);
        newMe.GetProperty("monthChange").ValueKind.ShouldBe(JsonValueKind.Null);

        (await CodeOf(await fresh.Http.GetAsync($"{Rating}?district=Baku"), HttpStatusCode.BadRequest)).ShouldBe("Validation.District");
        (await CodeOf(await fresh.Http.GetAsync($"{Rating}?cursor=abc"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Cursor");
        (await CodeOf(await fresh.Http.GetAsync($"{Rating}?pageSize=0"), HttpStatusCode.BadRequest)).ShouldBe("Validation.PageSize");
    }

    [Fact]
    public async Task The_month_should_count_only_its_own_changes()
    {
        var player = await NewPlayerAsync("Monthly", rating: 1500);
        var month = BakuTime.MonthStart(_clock.GetUtcNow());
        // The last one is from the time when the player was new: it would tell the hidden rating.
        foreach (var (at, delta, wasNew) in new[]
                 {
                     (month.AddSeconds(-1), 40, false), (month, 7, false), (month.AddSeconds(1), -3, false), (month, 11, true),
                 })
        {
            await using var command = _postgres.DataSource.CreateCommand("""
                INSERT INTO players.rating_changes (player_id, kind, match_id, delta, rating_after, k_factor, was_new, at)
                VALUES (@id, 'Match', gen_random_uuid(), @delta, 1500, 48, @new, @at)
                """);
            command.Parameters.AddWithValue("id", player.Id);
            command.Parameters.AddWithValue("delta", delta);
            command.Parameters.AddWithValue("new", wasNew);
            command.Parameters.AddWithValue("at", at);
            await command.ExecuteNonQueryAsync();
        }

        (await JsonOf(await player.Http.GetAsync(Rating))).GetProperty("me").GetProperty("monthChange").GetInt32().ShouldBe(4);
    }

    [Theory]
    [InlineData("UPDATE players.rating_changes SET delta = 1")]
    [InlineData("DELETE FROM players.rating_changes")]
    [InlineData("TRUNCATE players.rating_changes")]
    public async Task The_database_should_refuse_to_change_the_log(string sql) =>
        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(sql))).Message.ShouldContain("append-only");

    [Fact]
    public async Task One_match_should_count_once_per_player()
    {
        var player = await NewPlayerAsync("Once");
        var insert = $"""
            INSERT INTO players.rating_changes (player_id, kind, match_id, delta, rating_after, k_factor, was_new, at)
            VALUES ('{player.Id}', 'Match', '{Guid.NewGuid()}', 5, 1205, 48, true, now())
            """;
        await ExecuteAsync(insert);
        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(insert))).SqlState.ShouldBe("23505");
    }

    // ---- the experience stays inside ----

    [Fact]
    public async Task No_answer_should_tell_the_experience_or_the_start_rating()
    {
        var player = NewUser();
        var friend = await NewPlayerAsync("Friend");
        var name = "Secret " + Letters();
        var bodies = new List<string> { await (await CreateAsync(player, name, experience: "Club")).Content.ReadAsStringAsync() };
        await RequestAsync(player, friend);
        var admin = _factory.ClientFor(Guid.NewGuid(), Roles.Admin);

        foreach (var (http, url) in new[]
                 {
                     (player.Http, Me), (player.Http, Rating), (friend.Http, $"/api/v1/players/{player.Id}"),
                     (friend.Http, $"/api/v1/players?search={name}"), (friend.Http, $"{Friends}/requests"),
                     (admin, $"/api/v1/admin/users?search={name}"),
                 })
        {
            var response = await http.GetAsync(url);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, url);
            bodies.Add(await response.Content.ReadAsStringAsync());
        }

        bodies.Add(await (await PutProfileAsync(player, name)).Content.ReadAsStringAsync());
        foreach (var body in bodies)
        {
            body.ShouldNotContain("experience", Case.Insensitive);
            body.ShouldNotContain("Club");
            body.ShouldNotContain("1300");
        }
    }

    [Fact]
    public async Task Only_the_creation_request_should_have_an_experience_in_the_document()
    {
        await using var factory = new DevelopmentFactory(_postgres);
        using var document = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json"));

        document.RootElement.GetProperty("components").GetProperty("schemas").EnumerateObject()
            .Where(s => s.Value.TryGetProperty("properties", out var properties)
                && properties.EnumerateObject().Any(p => p.Name.Contains("experience", StringComparison.OrdinalIgnoreCase)))
            .Select(s => s.Name)
            .ShouldBe(["CreateMyProfileRequest"]);
    }

    // ---- cards and search ----

    [Fact]
    public async Task Search_should_ignore_accents_and_show_the_friendship()
    {
        var tag = Letters();
        var me = await NewPlayerAsync($"Şəmsi {tag}");
        var asked = await NewPlayerAsync($"Əsgər {tag}", rating: 1444);
        var asks = await NewPlayerAsync($"İlqar {tag}");
        var friend = await NewPlayerAsync($"Zaur {tag}");
        await RequestAsync(me, asked);
        await RequestAsync(asks, me);
        await BefriendAsync(me, friend);

        var found = (await JsonOf(await me.Http.GetAsync($"/api/v1/players?search={tag.ToUpperInvariant()}"))).EnumerateArray().ToList();
        found.Select(f => (f.GetProperty("id").GetGuid(), f.GetProperty("friendship").GetString())).ShouldBe(
            [(asked.Id, "RequestSent"), (asks.Id, "RequestReceived"), (friend.Id, "Friends")]);
        found[0].GetProperty("rating").GetInt32().ShouldBe(1444);
        ShouldBeNew(found[1]);
        found[0].TryGetProperty("phone", out _).ShouldBeFalse();

        (await JsonOf(await me.Http.GetAsync($"/api/v1/players?search=ilqar {tag}"))).GetArrayLength().ShouldBe(1);
        (await JsonOf(await me.Http.GetAsync("/api/v1/players?search=%25%25"))).GetArrayLength().ShouldBe(0);
        (await CodeOf(await me.Http.GetAsync("/api/v1/players?search=a"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Search");
        (await CodeOf(await me.Http.GetAsync("/api/v1/players"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Search");

        (await FriendshipAsync(me, me)).ShouldBe("Self");
        (await FriendshipAsync(asked, friend)).ShouldBe("None");
        (await FriendshipAsync(asked, me)).ShouldBe("RequestReceived");
        (await CodeOf(await me.Http.GetAsync($"/api/v1/players/{Guid.NewGuid()}"), HttpStatusCode.NotFound)).ShouldBe("Players.PlayerNotFound");
    }

    // ---- friends ----

    [Fact]
    public async Task A_request_should_be_accepted_declined_and_the_friend_removed()
    {
        var (a, b) = (await NewPlayerAsync("Aa"), await NewPlayerAsync("Bb"));

        (await RequestAsync(a, b)).ShouldBe("RequestSent");
        (await RequestAsync(a, b)).ShouldBe("RequestSent");
        (await CodeOf(await PostAsync(a, b, "accept"), HttpStatusCode.NotFound)).ShouldBe("Players.RequestNotFound");
        (await PostAsync(a, b, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FriendshipAsync(b, a)).ShouldBe("RequestReceived", "the sender cannot answer for the other");
        (await a.Http.DeleteAsync($"{Friends}/{b.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FriendshipAsync(b, a)).ShouldBe("RequestReceived", "removing a friend leaves an open request");
        (await JsonOf(await b.Http.GetAsync(Me))).GetProperty("requestCount").GetInt32().ShouldBe(1);

        (await PostAsync(b, a, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await PostAsync(b, a, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FriendshipAsync(a, b)).ShouldBe("None");

        await RequestAsync(a, b);
        (await PostAsync(b, a, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await PostAsync(b, a, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CodeOf(await PostAsync(b, a, "decline"), HttpStatusCode.Conflict)).ShouldBe("Players.AlreadyFriends");
        (await RequestAsync(b, a)).ShouldBe("Friends");
        (await JsonOf(await a.Http.GetAsync(Me))).GetProperty("friendCount").GetInt32().ShouldBe(1);

        (await a.Http.DeleteAsync($"{Friends}/{b.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FriendshipAsync(b, a)).ShouldBe("None");
    }

    [Fact]
    public async Task Friends_should_need_profiles_and_two_players()
    {
        var player = await NewPlayerAsync("Aa");
        var nobody = NewUser();

        (await CodeOf(await PostAsync(player, player, "request"), HttpStatusCode.Conflict)).ShouldBe("Players.CannotBefriendSelf");
        (await CodeOf(await PostAsync(player, nobody, "request"), HttpStatusCode.NotFound)).ShouldBe("Players.PlayerNotFound");
        foreach (var response in new[]
                 {
                     await PostAsync(nobody, player, "request"), await PostAsync(nobody, player, "accept"),
                     await PostAsync(nobody, player, "decline"), await nobody.Http.DeleteAsync($"{Friends}/{player.Id}"),
                     await nobody.Http.GetAsync(Friends), await nobody.Http.GetAsync($"{Friends}/requests"),
                 })
        {
            (await CodeOf(response, HttpStatusCode.NotFound)).ShouldBe("Players.ProfileNotFound");
        }
    }

    [Fact]
    public async Task Crossed_requests_should_always_end_as_one_friendship()
    {
        for (var round = 0; round < 10; round++)
        {
            var (a, b) = (await NewPlayerAsync("Aa"), await NewPlayerAsync("Bb"));

            var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => i % 2 == 0 ? RequestAsync(a, b) : RequestAsync(b, a)));

            answers.ShouldAllBe(f => f == "RequestSent" || f == "Friends");
            (await FriendshipAsync(a, b)).ShouldBe("Friends");
            (await ScalarAsync("SELECT count(*) FROM players.friendships WHERE low_id = @id OR high_id = @id", a.Id)).ShouldBe(1L);
        }
    }

    [Fact]
    public async Task Parallel_accept_and_decline_should_agree_with_the_result()
    {
        for (var round = 0; round < 10; round++)
        {
            var (a, b) = (await NewPlayerAsync("Aa"), await NewPlayerAsync("Bb"));
            await RequestAsync(a, b);

            var responses = await Task.WhenAll(PostAsync(b, a, "accept"), PostAsync(b, a, "decline"));

            var accepted = responses[0].StatusCode == HttpStatusCode.NoContent;
            responses[1].StatusCode.ShouldBe(accepted ? HttpStatusCode.Conflict : HttpStatusCode.NoContent);
            (await FriendshipAsync(a, b)).ShouldBe(accepted ? "Friends" : "None");
        }
    }

    [Fact]
    public async Task Friends_should_be_listed_by_name_and_requests_newest_first()
    {
        var me = await NewPlayerAsync("Me");
        string[] names = ["Çingiz", "Anar", "Əli", "Anar", "Vüsal"];
        foreach (var name in names)
        {
            await BefriendAsync(await NewPlayerAsync(name), me);
        }

        var senders = new List<Guid>();
        foreach (var minutes in new[] { 1, 0, 1 })   // two at the same moment
        {
            _clock.Advance(TimeSpan.FromMinutes(minutes));
            var sender = await NewPlayerAsync("Sender");
            await RequestAsync(sender, me);
            senders.Add(sender.Id);
        }

        var friends = await PagesAsync(me, Friends);
        friends.Select(f => f.GetProperty("name").GetString()).ShouldBe(["Anar", "Anar", "Çingiz", "Əli", "Vüsal"]);
        friends.Select(f => f.GetProperty("id").GetGuid()).Distinct().Count().ShouldBe(5);
        var found = await JsonOf(await me.Http.GetAsync($"{Friends}?search=ANAR"));
        found.GetProperty("total").GetInt32().ShouldBe(2);

        var requests = (await PagesAsync(me, $"{Friends}/requests")).Select(r => r.GetProperty("id").GetGuid()).ToList();
        requests[0].ShouldBe(senders[2]);
        requests.ShouldBe(senders, ignoreOrder: true);

        (await CodeOf(await me.Http.GetAsync($"{Friends}?cursor=abc"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Cursor");
        (await CodeOf(await me.Http.GetAsync($"{Friends}/requests?cursor=abc"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Cursor");
    }

    [Fact]
    public async Task Too_many_requests_should_be_stopped_per_player()
    {
        var player = await NewPlayerAsync("Spam");
        var other = await NewPlayerAsync("Other");

        for (var i = 0; i < 15; i++)
        {
            (await PostAsync(player, other, "request")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await PostAsync(player, other, "request")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await RequestAsync(other, player)).ShouldBe("Friends");
    }

    // ---- helpers ----

    private sealed record Player(Guid Id, HttpClient Http);

    private Player NewUser()
    {
        var id = Guid.NewGuid();
        return new Player(id, _factory.ClientFor(id, Roles.Player));
    }

    /// <summary>With a rating, a player whose ten first matches are over.</summary>
    private async Task<Player> NewPlayerAsync(string name, string district = "Yasamal", int? rating = null)
    {
        var player = NewUser();
        (await CreateAsync(player, name, district: district)).StatusCode.ShouldBe(HttpStatusCode.Created);
        if (rating is { } value)
        {
            await ExecuteAsync($"UPDATE players.players SET rating = {value}, rated_matches = 10 WHERE id = '{player.Id}'");
        }

        return player;
    }

    /// <summary>Letters only: a name cannot have digits.</summary>
    private static string Letters() => string.Concat(Guid.NewGuid().ToString("N").Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));

    private static Task<HttpResponseMessage> CreateAsync(
        Player player, string name, string position = "Forward", string district = "Yasamal", string experience = "Regular") =>
        player.Http.PostAsJsonAsync(Me, new { name, position, district, experience });

    private static Task<HttpResponseMessage> PutProfileAsync(
        Player player, string name, string position = "Forward", string district = "Yasamal") =>
        player.Http.PutAsJsonAsync(Me, new { name, position, district });

    private static Task<HttpResponseMessage> UploadAsync(Player player, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return player.Http.PutAsync($"{Me}/photo", new MultipartFormDataContent { { part, "file", "me.jpg" } });
    }

    private static Task<HttpResponseMessage> PostAsync(Player from, Player to, string action) =>
        from.Http.PostAsync($"{Friends}/{to.Id}/{action}", content: null);

    private static async Task<string?> RequestAsync(Player from, Player to) =>
        (await JsonOf(await PostAsync(from, to, "request"))).GetProperty("friendship").GetString();

    private static async Task BefriendAsync(Player from, Player to)
    {
        await RequestAsync(from, to);
        (await PostAsync(to, from, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static async Task<string?> FriendshipAsync(Player viewer, Player player) =>
        (await JsonOf(await viewer.Http.GetAsync($"/api/v1/players/{player.Id}"))).GetProperty("friendship").GetString();

    private static async Task<List<JsonElement>> PagesAsync(Player player, string url)
    {
        var items = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var page = await JsonOf(await player.Http.GetAsync($"{url}?pageSize=1{(cursor is null ? "" : $"&cursor={cursor}")}"));
            items.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null && items.Count < 100);

        return items;
    }

    private static void ShouldBeNew(JsonElement player)
    {
        player.GetProperty("isNew").GetBoolean().ShouldBeTrue();
        player.GetProperty("rating").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    }

    private async Task<object?> ScalarAsync(string sql, Guid id)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = _postgres.DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }
}
