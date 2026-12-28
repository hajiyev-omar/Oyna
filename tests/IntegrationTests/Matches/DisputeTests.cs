using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Common.Identity;
using IntegrationTests.Fields;
using Matches.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Matches.ResultHarness;

namespace IntegrationTests.Matches;

/// <summary>M-26 to M-26d, A-09 and A-10: statements, files, the question to the players and the decision.</summary>
[Collection(PostgresCollection.Name)]
public sealed class DisputeTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private const string Admin = "/api/v1/admin/disputes";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Mp4 = [0, 0, 0, 24, .. Encoding.ASCII.GetBytes("ftypisom"), 5, 6, 7];

    private readonly ResultHarness _harness = new(postgres, files.Settings);
    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        await _harness.InitializeAsync();
        _admin = _harness.Matches.Api.ClientFor(Guid.NewGuid(), Roles.Admin);
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task A_dispute_should_go_from_two_scores_to_a_decision_and_the_rating()
    {
        var (match, id) = await DisputedAsync();
        var (captainA, captainB, player) = (match.A[0], match.B[0], match.A[1]);
        var mine = (await ResultAsync(captainA, match)).GetProperty("disputes").EnumerateArray().ShouldHaveSingleItem();
        (TextOf(mine, "kind"), TextOf(mine, "needsStatement")).ShouldBe(("Score", "True"));
        (await ResultAsync(player, match)).GetProperty("disputes").GetArrayLength().ShouldBe(0);

        await JsonOf(await WriteAsync(captainA, id, "We won 5:3"));
        var view = await JsonOf(await WriteAsync(captainA, id, "  We won 5:3, I am sure  "));
        TextOf(view, "text").ShouldBe("We won 5:3, I am sure");
        view.GetProperty("myScore").GetRawText().ShouldBe("""{"scoreA":5,"scoreB":3}""");
        view.GetProperty("otherScore").GetRawText().ShouldBe("""{"scoreA":4,"scoreB":4}""");
        var ofB = await (await captainB.Http.GetAsync(Of(id))).Content.ReadAsStringAsync();
        ofB.ShouldNotContain("I am sure", Case.Sensitive, "the statement is only for the moderator");

        await NoContentAsync(await _admin.PostAsync($"{Admin}/{id}/ask", null));
        await NoContentAsync(await _admin.PostAsync($"{Admin}/{id}/ask", null));
        (await ResultAsync(player, match)).GetProperty("questions").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("scoreB").GetRawText().ShouldBe("""{"scoreA":4,"scoreB":4}""");
        await NoContentAsync(await AnswerAsync(player, id, "ScoreA"));
        await NoContentAsync(await AnswerAsync(captainB, id, "ScoreB"));
        await ShouldFailAsync(await AnswerAsync(player, id, "DontKnow"), HttpStatusCode.Conflict, "Matches.AlreadyAnswered");
        await ShouldFailAsync(await AnswerAsync(player, id, "scoreA"), HttpStatusCode.BadRequest, "Validation.Answer");
        TextOf((await ResultAsync(player, match)).GetProperty("questions")[0], "answer").ShouldBe("ScoreA");
        var counts = (await JsonOf(await captainB.Http.GetAsync(Of(id)))).GetProperty("answers");
        (TextOf(counts, "scoreA"), TextOf(counts, "scoreB"), TextOf(counts, "notAnswered")).ShouldBe(("1", "1", "2"));

        var full = await JsonOf(await _admin.GetAsync($"{Admin}/{id}"));
        (TextOf(full.GetProperty("first"), "text"), TextOf(full.GetProperty("second"), "text")).ShouldBe(("We won 5:3, I am sure", ""));
        full.GetProperty("entries").GetArrayLength().ShouldBe(4);
        full.GetProperty("question").GetProperty("answers").EnumerateArray()
            .Select(a => (TextOf(a.GetProperty("player"), "name"), TextOf(a, "answer")))
            .ShouldBe([(player.Name, "ScoreA"), (captainB.Name, "ScoreB")], ignoreOrder: true);

        await NoContentAsync(await DecideAsync(_admin, id, "ScoreA", "The players say so"));
        (await _harness.StateAsync(match)).ShouldBe("Accepted/Admin 5:3");
        var decided = (await JsonOf(await captainB.Http.GetAsync(Of(id)))).GetProperty("decision");
        (TextOf(decided, "decision"), TextOf(decided, "reason")).ShouldBe(("ScoreA", "The players say so"));
        (await LogAsync(id)).ShouldBe("DisputeAsked,DisputeDecided:ScoreA:The players say so");
        await ShouldFailAsync(await WriteAsync(captainB, id, "too late"), HttpStatusCode.Conflict, "Matches.DisputeDecided");

        await _harness.FinalizeAsync(match);
        (await _harness.RatingLinesAsync(match.Id, 4))[captainA.Id].ShouldBe("Match 12");
    }

    [Fact]
    public async Task A_dispute_after_an_agreement_should_stop_the_rating()
    {
        var match = await _harness.PlayedAsync();
        await AgreeAsync(match);
        (await ResultAsync(match.B[1], match)).GetProperty("me").GetProperty("canDisputeScore").GetBoolean().ShouldBeTrue();

        var response = await OpenScoreAsync(match.B[1], match, 5, 4);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var dispute = await JsonOf(response);
        TextOf(dispute.GetProperty("otherParty"), "name").ShouldBe(match.A[0].Name);
        var again = await OpenScoreAsync(match.B[1], match, 5, 4);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        TextOf(await JsonOf(again), "id").ShouldBe(TextOf(dispute, "id"));
        await ShouldFailAsync(await OpenScoreAsync(match.A[1], match, 9, 9), HttpStatusCode.Conflict, "Matches.DisputeExists");

        _harness.Matches.Clock.Advance(TimeSpan.FromHours(30));
        await _harness.ResultFinalTimerAsync(match);
        (await _harness.StateAsync(match)).ShouldBe("Disputed");
        ResultEventsHandler.For(match.Id).ShouldBeEmpty();

        await NoContentAsync(await DecideAsync(_admin, IdOf(dispute), "NoResult"));
        (await ResultEventsHandler.WaitForAsync(match.Id)).ScoreA.ShouldBeNull();
        (await _harness.StateAsync(match)).ShouldBe("Final/NoResult");
    }

    [Fact]
    public async Task A_report_about_a_person_should_go_to_the_player_and_the_moderator()
    {
        var match = await _harness.PlayedAsync();
        await AgreeAsync(match);
        var (author, accused) = (match.A[1], match.B[1]);

        var id = IdOf(await JsonOf(await ReportAsync(author, match, accused)));

        var view = await JsonOf(await accused.Http.GetAsync(Of(id)));
        (TextOf(view, "kind"), TextOf(view, "openedByMe"), TextOf(view.GetProperty("player"), "id"), TextOf(view, "text"))
            .ShouldBe(("Person", "False", accused.Id.ToString(), ""));
        await JsonOf(await WriteAsync(accused, id, "It was me"));
        await ShouldFailAsync(await match.A[0].Http.GetAsync(Of(id)), HttpStatusCode.NotFound, "Matches.DisputeNotFound");
        await ShouldFailAsync(await WriteAsync(match.A[0], id, "me too"), HttpStatusCode.NotFound, "Matches.DisputeNotFound");
        await ShouldFailAsync(await DecideAsync(_admin, id, "ScoreA"), HttpStatusCode.BadRequest, "Validation.Decision");
        await NoContentAsync(await DecideAsync(_admin, id, "Rejected"));

        await _harness.FinalizeAsync(match);
        await _harness.RatingLinesAsync(match.Id, 4);
    }

    [Theory]
    [InlineData("""{"kind":"Score","text":"text"}""", "Validation.Score")]
    [InlineData("""{"kind":"Score","text":"text","score":{"scoreA":100,"scoreB":0}}""", "Validation.Score")]
    [InlineData("""{"kind":"Person","text":"text"}""", "Validation.PlayerId")]
    [InlineData("""{"kind":"person","text":"text"}""", "Validation.Kind")]
    [InlineData("""{"kind":"Score","text":" a ","score":{"scoreA":1,"scoreB":0}}""", "Validation.Text")]
    public async Task A_wrong_dispute_should_be_refused(string body, string code)
    {
        var player = await _harness.Matches.PlayerAsync();
        var response = await player.Http.PostAsync(
            $"{MatchesUrl}/{Guid.NewGuid()}/disputes", new StringContent(body, Encoding.UTF8, "application/json"));
        await ShouldFailAsync(response, HttpStatusCode.BadRequest, code);
    }

    // ---- files ----

    [Fact]
    public async Task Files_should_be_seen_only_by_their_author_and_admins()
    {
        var (match, id) = await DisputedAsync();
        var photo = await JsonOf(await UploadAsync(match.A[0], id, Png));
        var video = await JsonOf(await UploadAsync(match.A[0], id, Mp4));
        (TextOf(photo, "contentType"), TextOf(video, "contentType")).ShouldBe(("image/png", "video/mp4"));
        var url = $"{Of(id)}/files/{IdOf(video)}";

        var mine = await match.A[0].Http.GetAsync(url);
        (await mine.Content.ReadAsByteArrayAsync()).ShouldBe(Mp4);
        mine.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await (await _admin.GetAsync(url)).Content.ReadAsByteArrayAsync()).ShouldBe(Mp4);
        await ShouldFailAsync(await match.B[0].Http.GetAsync(url), HttpStatusCode.NotFound, "Matches.FileNotFound");
        (await JsonOf(await match.B[0].Http.GetAsync(Of(id)))).GetProperty("files").GetArrayLength().ShouldBe(0);
        (await JsonOf(await _admin.GetAsync($"{Admin}/{id}"))).GetProperty("first").GetProperty("files").GetArrayLength().ShouldBe(2);

        await ShouldFailAsync(await UploadAsync(match.A[0], id, Mp4), HttpStatusCode.Conflict, "Matches.TooManyFiles");
        await ShouldFailAsync(await UploadAsync(match.A[1], id, Png), HttpStatusCode.NotFound, "Matches.DisputeNotFound");
        await ShouldFailAsync(await UploadAsync(match.B[0], id, "%PDF-1.7 abcdef"u8.ToArray()), HttpStatusCode.BadRequest, "Matches.FileTypeNotAllowed");
        await ShouldFailAsync(await UploadAsync(match.B[0], id, []), HttpStatusCode.BadRequest, "Matches.FileTypeNotAllowed");
        await ShouldFailAsync(
            await UploadAsync(match.B[0], id, [.. Png, .. new byte[10 * 1024 * 1024]]), HttpStatusCode.BadRequest, "Matches.FileTooLarge");
        var large = await JsonOf(await UploadAsync(match.B[0], id, [.. Mp4, .. new byte[35 * 1024 * 1024]]));
        large.GetProperty("sizeBytes").GetInt64().ShouldBe(Mp4.Length + (35 * 1024 * 1024));

        await NoContentAsync(await DecideAsync(_admin, id, "ScoreA"));
        await ShouldFailAsync(await UploadAsync(match.B[0], id, Png), HttpStatusCode.Conflict, "Matches.DisputeDecided");
    }

    [Fact]
    public async Task Parallel_uploads_should_not_pass_the_limit()
    {
        var (match, id) = await DisputedAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => UploadAsync(match.A[0], id, Png))));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(3);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(5);
        (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.dispute_files WHERE dispute_id = '{id}'")).ShouldBe(3);
    }

    // ---- the moderator ----

    [Fact]
    public async Task The_list_should_show_open_disputes_first_come_first_and_only_to_admins()
    {
        var (first, firstId) = await DisputedAsync();
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(1));
        await JsonOf(await ReportAsync(first.B[1], first, first.A[1]));

        var open = await JsonOf(await _admin.GetAsync($"{Admin}?pageSize=100"));
        var rows = open.GetProperty("items").EnumerateArray()
            .Where(d => TextOf(d.GetProperty("match"), "id") == first.Id.ToString()).ToList();
        rows.Select(d => TextOf(d, "kind")).ShouldBe(["Score", "Person"]);
        rows.Select(d => TextOf(d.GetProperty("openedBy"), "isCaptain")).ShouldBe(["True", "False"]);
        rows.Select(d => TextOf(d.GetProperty("openedBy"), "side")).ShouldBe(["B", "B"]);
        TextOf(open, "openCount").ShouldBe(TextOf(open, "total"));
        await using var scope = _harness.Matches.Api.Services.CreateAsyncScope();
        var facade = scope.ServiceProvider.GetRequiredService<IMatchesQueries>();
        var waiting = await facade.CountOpenDisputesAsync(CancellationToken.None);
        waiting.ToString().ShouldBe(TextOf(open, "openCount"));

        await NoContentAsync(await DecideAsync(_admin, firstId, "NoResult"));
        (await facade.CountOpenDisputesAsync(CancellationToken.None)).ShouldBeLessThan(waiting);
        var decided = await JsonOf(await _admin.GetAsync($"{Admin}?tab=Decided&pageSize=100"));
        decided.GetProperty("items").EnumerateArray()
            .Count(d => TextOf(d.GetProperty("match"), "id") == first.Id.ToString() && TextOf(d, "decision") == "NoResult").ShouldBe(2);

        await ShouldFailAsync(await _admin.GetAsync($"{Admin}?tab=open"), HttpStatusCode.BadRequest, "Validation.Tab");
        foreach (var url in new[] { Admin, $"{Admin}/{firstId}" })
        {
            (await first.A[0].Http.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await DecideAsync(first.A[0].Http, firstId, "ScoreA")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await first.A[0].Http.PostAsync($"{Admin}/{firstId}/ask", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task An_admin_should_not_decide_about_their_own_match()
    {
        var (match, id) = await DisputedAsync();
        var player = _harness.Matches.Api.ClientFor(match.A[1].Id, Roles.Player, Roles.Admin);

        await ShouldFailAsync(await DecideAsync(player, id, "ScoreA"), HttpStatusCode.Forbidden, "Matches.OwnMatch");
        await ShouldFailAsync(await DecideAsync(_admin, id, "ScoreA", "  "), HttpStatusCode.BadRequest, "Validation.Reason");
        await ShouldFailAsync(await DecideAsync(_admin, Guid.NewGuid(), "ScoreA"), HttpStatusCode.NotFound, "Matches.DisputeNotFound");
    }

    [Fact]
    public async Task Two_admins_at_once_should_give_one_decision()
    {
        var (match, id) = await DisputedAsync();
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(30));

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() =>
            DecideAsync(_harness.Matches.Api.ClientFor(Guid.NewGuid(), Roles.Admin), id, i % 2 == 0 ? "ScoreA" : "ScoreB"))));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(7);
        (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.admin_actions WHERE dispute_id = '{id}'")).ShouldBe(1);
        await ResultEventsHandler.WaitForAsync(match.Id);
        await _harness.RatingLinesAsync(match.Id, 4);
    }

    [Fact]
    public async Task One_player_should_answer_once_also_in_parallel()
    {
        var (match, id) = await DisputedAsync();
        await NoContentAsync(await _admin.PostAsync($"{Admin}/{id}/ask", null));

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() =>
            AnswerAsync(match.A[1], id, i % 2 == 0 ? "ScoreA" : "ScoreB"))));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(4, "the same answer again is fine");
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(4);
        (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.dispute_answers WHERE dispute_id = '{id}'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_dispute_against_the_final_timer_should_have_one_winner()
    {
        var match = await _harness.PlayedAsync();
        await AgreeAsync(match);
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(24));

        // About a person, so that only the state decides and not the time.
        var report = Task.Run(() => ReportAsync(match.A[1], match, match.B[1]));
        var timer = Task.Run(() => _harness.ResultFinalTimerAsync(match));
        await Task.WhenAll(report, timer);

        var state = await _harness.StateAsync(match);
        if ((await report).StatusCode == HttpStatusCode.Created)
        {
            state.ShouldBe("Accepted/Agreed 5:3");
            ResultEventsHandler.For(match.Id).ShouldBeEmpty();
        }
        else
        {
            (await CodeOf(await report)).ShouldBe("Matches.DisputeClosed");
            state.ShouldBe("Final/Agreed 5:3");
            await ResultEventsHandler.WaitForAsync(match.Id);
        }
    }

    [Theory]
    [InlineData("UPDATE matches.admin_actions SET reason = 'other'")]
    [InlineData("DELETE FROM matches.admin_actions")]
    [InlineData("TRUNCATE matches.admin_actions")]
    public async Task The_log_should_be_append_only(string sql) =>
        (await Should.ThrowAsync<PostgresException>(() => _harness.Matches.ExecuteAsync(sql)))
        .SqlState.ShouldBe(PostgresErrorCodes.RestrictViolation);

    // ---- helpers ----

    /// <summary>Side A says 5:3, side B 4:4.</summary>
    private async Task<(PlayedMatch Match, Guid DisputeId)> DisputedAsync()
    {
        var match = await _harness.PlayedAsync();
        await JsonOf(await ScoreAsync(match.A[0], match, 5, 3));
        await JsonOf(await ScoreAsync(match.B[0], match, 4, 4));
        return (match, await _harness.Matches.ScalarAsync<Guid>($"SELECT id FROM matches.disputes WHERE match_id = '{match.Id}'"));
    }

    private static string Of(Guid disputeId) => $"/api/v1/disputes/{disputeId}";

    private static Guid IdOf(JsonElement json) => json.GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> OpenScoreAsync(TestPlayer player, PlayedMatch match, int a, int b) =>
        player.Http.PostAsJsonAsync(
            $"{MatchesUrl}/{match.Id}/disputes", new { kind = "Score", score = new { scoreA = a, scoreB = b }, text = "It was not so" });

    private static Task<HttpResponseMessage> ReportAsync(TestPlayer player, PlayedMatch match, TestPlayer accused) =>
        player.Http.PostAsJsonAsync(
            $"{MatchesUrl}/{match.Id}/disputes", new { kind = "Person", playerId = accused.Id, text = "It was not that person" });

    private static Task<HttpResponseMessage> WriteAsync(TestPlayer player, Guid id, string text) =>
        player.Http.PutAsJsonAsync($"{Of(id)}/statement", new { text });

    private static Task<HttpResponseMessage> AnswerAsync(TestPlayer player, Guid id, string answer) =>
        player.Http.PostAsJsonAsync($"{Of(id)}/answer", new { answer });

    private static Task<HttpResponseMessage> UploadAsync(TestPlayer player, Guid id, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return player.Http.PostAsync($"{Of(id)}/files", new MultipartFormDataContent { { part, "file", "proof" } });
    }

    private static Task<HttpResponseMessage> DecideAsync(HttpClient admin, Guid id, string decision, string reason = "I have seen the video") =>
        admin.PostAsJsonAsync($"{Admin}/{id}/decide", new { decision, reason });

    private static async Task NoContentAsync(HttpResponseMessage response) =>
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());

    private Task<string> LogAsync(Guid id) => _harness.Matches.ScalarAsync<string>($"""
        SELECT string_agg(concat_ws(':', action, decision, reason), ',' ORDER BY action) FROM matches.admin_actions WHERE dispute_id = '{id}'
        """);
}
