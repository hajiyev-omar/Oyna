using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Common.Identity;
using IntegrationTests.Matches;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Community;

/// <summary>A-14: complaints, hiding, the writing ban, and undoing both. Hidden text never reaches a player.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ModerationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ForumHarness _forum = null!;
    private TestPlayer _murad = null!;
    private TestPlayer _ceyhun = null!;
    private TestPlayer _samir = null!;

    public async Task InitializeAsync()
    {
        _forum = await ForumHarness.StartAsync(postgres);
        _murad = await _forum.PlayerAsync("Murad");
        _ceyhun = await _forum.PlayerAsync("Ceyhun");
        _samir = await _forum.PlayerAsync("Samir");
    }

    public async Task DisposeAsync() => await _forum.DisposeAsync();

    [Fact]
    public async Task Complaints_should_be_one_card_per_message_with_the_past_of_the_author()
    {
        var topic = await _murad.Http.TopicAsync("Hakim yox idi", "Mübahisə oldu");
        await _forum.HideAsync(await _ceyhun.Http.ReplyAsync(topic, "Köhnə təhqir"));
        _forum.Clock.Advance(TimeSpan.FromMinutes(1));
        var insult = await _ceyhun.Http.ReplyAsync(topic, "Bacarıqsızlar!");
        var advert = await _samir.Http.TopicAsync("Ucuz forma satılır", section: "About");
        await _murad.Http.ComplainAsync(advert, "Advertising").ShouldBeAsync("NoContent");
        _forum.Clock.Advance(TimeSpan.FromMinutes(1));
        var firstAt = _forum.Now;
        await _murad.Http.ComplainAsync(insult).ShouldBeAsync("NoContent");
        await _samir.Http.ComplainAsync(insult, "Other", "Qışqırır").ShouldBeAsync("NoContent");
        await (await _forum.PlayerAsync("Fərid")).Http.ComplainAsync(insult).ShouldBeAsync("NoContent");

        var list = await _forum.Admin.ComplaintsAsync();

        list.Ids(id: "messageId").ShouldBe([insult, advert]);   // the most complaints first, though newer
        (list.GetProperty("total").GetInt32(), list.GetProperty("openComplaints").GetInt32()).ShouldBe((2, 4));
        var card = list.GetProperty("items")[0];
        (TextOf(card, "reason"), TextOf(card, "complaints"), TextOf(card, "title"), card.GetProperty("isTopic").GetBoolean())
            .ShouldBe(("Insult", "3", "Hakim yox idi", false));
        card.GetProperty("firstAt").GetDateTimeOffset().ShouldBe(firstAt);
        (await _forum.Admin.ComplaintsAsync("?page=2&pageSize=1")).Ids(id: "messageId").ShouldBe([advert]);

        var details = await _forum.Admin.MessageAsync(insult);
        TextOf(details.GetProperty("message"), "text").ShouldBe("Bacarıqsızlar!");
        TextOf(details.GetProperty("topic").GetProperty("first"), "text").ShouldBe("Mübahisə oldu");
        details.GetProperty("reasons").EnumerateArray().Select(r => $"{TextOf(r, "reason")} {TextOf(r, "count")}").ShouldBe(["Insult 2", "Other 1"]);
        details.GetProperty("complaints").EnumerateArray().Select(c => TextOf(c.GetProperty("player"), "name")).Order()
            .ShouldBe(["Fərid", "Murad", "Samir"]);
        details.GetProperty("authorPast").GetProperty("hiddenMessages").GetInt32().ShouldBe(1);

        // The badge of the menu counts complaints, as the title of the screen does.
        (await JsonOf(await _forum.Admin.GetAsync("/api/v1/admin/dashboard"))).GetProperty("forum").GetProperty("openComplaints").GetInt32()
            .ShouldBe(4);
    }

    [Fact]
    public async Task Only_admins_should_moderate()
    {
        var topic = await _ceyhun.Http.TopicAsync();
        await _murad.Http.ComplainAsync(topic);
        var everyoneElse = _forum.Api.ClientFor(_murad.Id, Roles.Player, Roles.Owner, Roles.Staff, Roles.CompanyHr);

        foreach (var call in new Func<HttpClient, Task<HttpResponseMessage>>[]
                 {
                     c => c.GetAsync($"{ForumCalls.Admin}/complaints"), c => c.GetAsync($"{ForumCalls.Admin}/messages/{topic}"),
                     c => c.DecideAsync(topic), c => c.ShowAsync(topic), c => c.LiftBanAsync(_ceyhun.Id), c => c.PinAsync(topic),
                     c => c.UnpinAsync(topic),
                 })
        {
            (await call(everyoneElse)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await call(_forum.Api.CreateClient())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await _forum.LogAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Rejecting_should_close_the_complaints_and_leave_the_message()
    {
        var topic = await _ceyhun.Http.TopicAsync();
        await _murad.Http.ComplainAsync(topic);
        await _samir.Http.ComplainAsync(topic, "Advertising");
        var before = await SeenAsync(topic);

        await _forum.Admin.DecideAsync(topic, "Reject").ShouldBeAsync("NoContent");

        (await SeenAsync(topic)).ShouldBe(before);
        await _murad.Http.ComplainAsync(topic).ShouldBeAsync("NoContent");   // a repeat opens nothing again
        await _murad.Http.ComplainAsync(topic, "FalseReview").ShouldBeAsync("Community.AlreadyComplained");
        (await _forum.Admin.ComplaintsAsync()).GetProperty("openComplaints").GetInt32().ShouldBe(0);
        await _forum.Admin.DecideAsync(topic).ShouldBeAsync("Community.NothingToDecide");
        await _forum.Admin.DecideAsync(topic, "Delete").ShouldBeAsync("Validation.Decision");
        await _forum.Admin.DecideAsync(Guid.NewGuid()).ShouldBeAsync("Community.MessageNotFound");
        await (await _forum.PlayerAsync()).Http.ComplainAsync(topic).ShouldBeAsync("NoContent");   // somebody else can
        await _forum.Admin.DecideAsync(topic).ShouldBeAsync("NoContent");
        (await _forum.LogAsync()).ShouldBe("ComplaintsRejected: Insult 1, Advertising 1 | MessageHidden: Insult 1");
    }

    /// <summary>Every answer a player can get, as text: no field, quote, list or repeated request gives a hidden text or title away.</summary>
    [Fact]
    public async Task No_player_should_get_a_hidden_text_from_any_call()
    {
        const string secret = "GİZLİ";
        var (topicRequest, replyRequest) = (Guid.NewGuid(), Guid.NewGuid());
        var topic = await _murad.Http.TopicAsync("Açıq mövzu", "Açıq mətn");
        var reply = (await JsonOf(await _ceyhun.Http.PostReplyAsync(topic, $"{secret} cavab", requestId: replyRequest))).GetProperty("id").GetGuid();
        await _samir.Http.ReplyAsync(topic, "Sitat ilə", quotedId: reply);
        var hiddenTopic = (await JsonOf(await _ceyhun.Http.PostTopicAsync($"{secret} mövzu", $"{secret} mətn", requestId: topicRequest)))
            .GetProperty("id").GetGuid();
        await _samir.Http.ReplyAsync(hiddenTopic, "Mövzuya sitat", quotedId: hiddenTopic);
        await _samir.Http.LikeAsync(hiddenTopic);
        await _samir.Http.LikeAsync(reply);
        (await AnswersAsync()).ShouldContain(secret);   // the sweep does see it before
        await _forum.HideAsync(reply);
        await _forum.HideAsync(hiddenTopic);

        var after = await AnswersAsync();

        after.ShouldNotContain(secret);
        after.ShouldNotContain("Ceyhun");
        after.ShouldNotContain(_ceyhun.Id.ToString());
        var view = await _samir.Http.ReadAsync(topic);
        var gone = view.GetProperty("replies").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == reply);
        (gone.GetProperty("isHidden").GetBoolean(), gone.GetProperty("text").ValueKind, gone.GetProperty("likes").GetInt32())
            .ShouldBe((true, JsonValueKind.Null, 0));
        view.GetProperty("replies").EnumerateArray().Single(r => TextOf(r, "text") == "Sitat ilə")
            .GetProperty("quote").GetProperty("isHidden").GetBoolean().ShouldBeTrue();
        view.GetProperty("replyCount").GetInt32().ShouldBe(1);
        var closed = await _samir.Http.ReadAsync(hiddenTopic);
        (closed.GetProperty("isHidden").GetBoolean(), closed.GetProperty("title").ValueKind).ShouldBe((true, JsonValueKind.Null));
        closed.GetProperty("replies").EnumerateArray().Select(r => TextOf(r, "text")).ShouldBe(["Mövzuya sitat"]);
        (await _samir.Http.ListAsync()).Ids().ShouldBe([topic]);

        await _samir.Http.PostReplyAsync(hiddenTopic).ShouldBeAsync("Community.TopicHidden");
        await _samir.Http.PostReplyAsync(topic, quotedId: reply).ShouldBeAsync("Community.MessageHidden");
        await _murad.Http.LikeAsync(reply).ShouldBeAsync("Community.MessageHidden");
        await _samir.Http.UnlikeAsync(reply).ShouldBeAsync("Community.MessageHidden");
        await _murad.Http.ComplainAsync(reply).ShouldBeAsync("Community.MessageHidden");

        // Admins do get it.
        TextOf((await _forum.Admin.MessageAsync(reply)).GetProperty("message"), "text").ShouldBe($"{secret} cavab");
        TextOf((await _forum.Admin.MessageAsync(hiddenTopic)).GetProperty("topic"), "title").ShouldBe($"{secret} mövzu");
        (await _forum.Admin.ComplaintsAsync("?tab=Hidden")).Ids(id: "messageId").Order().ShouldBe(new[] { reply, hiddenTopic }.Order());

        async Task<string> AnswersAsync()
        {
            var answers = new List<string>();
            foreach (var player in new[] { _samir, _murad, _ceyhun })
            {
                foreach (var path in new[]
                         {
                             "", "/topics?section=Tactics", "/topics?section=Tactics&sort=Popular", $"/topics/{topic}", $"/topics/{hiddenTopic}",
                             $"/topics/{topic}?pageSize=1", "/complexes",
                         })
                {
                    answers.Add(await TextAsync(await player.Http.GetAsync(ForumCalls.Forum + path)));
                }
            }

            answers.Add(await TextAsync(await _ceyhun.Http.PostReplyAsync(topic, $"{secret} cavab", requestId: replyRequest)));
            answers.Add(await TextAsync(await _ceyhun.Http.PostTopicAsync($"{secret} mövzu", $"{secret} mətn", requestId: topicRequest)));
            return string.Join('\n', answers);
        }
    }

    [Fact]
    public async Task Showing_again_should_bring_everything_back_as_it_was()
    {
        var liked = await _ceyhun.Http.TopicAsync("Bəyənilən mövzu", "Mətn");
        var other = await _murad.Http.TopicAsync("Başqa mövzu");
        var reply = await _ceyhun.Http.ReplyAsync(other, "Cavab");
        await _samir.Http.ReplyAsync(other, "Sitat", quotedId: reply);
        await _samir.Http.ReplyAsync(liked);
        await _samir.Http.LikeAsync(liked);
        await _murad.Http.LikeAsync(liked);
        await _murad.Http.LikeAsync(reply);
        await _forum.Admin.PinAsync(await _samir.Http.TopicAsync("Sabit mövzu")).ShouldBeAsync("NoContent");
        await _forum.Admin.PinAsync(other).ShouldBeAsync("NoContent");
        await _forum.Admin.UnpinAsync(other).ShouldBeAsync("NoContent");
        var before = await SeenAsync(liked, other);
        (await _samir.Http.StartAsync()).GetProperty("popular")[0].GetProperty("id").GetGuid().ShouldBe(liked);

        await _forum.HideAsync(liked);
        await _forum.HideAsync(reply);
        (await SeenAsync(liked, other)).ShouldNotBe(before);
        (await _samir.Http.StartAsync()).GetProperty("popular").EnumerateArray().ShouldAllBe(t => t.GetProperty("id").GetGuid() != liked);
        await _forum.Admin.ShowAsync(liked).ShouldBeAsync("NoContent");
        await _forum.Admin.ShowAsync(reply, " Sitatdır, təhqir deyil ").ShouldBeAsync("NoContent");

        (await SeenAsync(liked, other)).ShouldBe(before);
        await _samir.Http.PostReplyAsync(liked).ShouldBeAsync("Created");
        await _forum.Admin.ShowAsync(liked).ShouldBeAsync("Community.NotHidden");
        (await _forum.Admin.ComplaintsAsync("?tab=Hidden")).GetProperty("total").GetInt32().ShouldBe(0);

        // The old decisions stay where they were.
        (await _forum.ScalarAsync<string>("""
            SELECT string_agg(action || coalesce('/' || reason, ''), ' ' ORDER BY xmin::text::bigint) FROM community.admin_actions WHERE action LIKE 'Message%'
            """)).ShouldBe("MessageHidden MessageHidden MessageShown/Səhvən gizlədilib MessageShown/Sitatdır, təhqir deyil");
        (await _forum.Admin.MessageAsync(reply)).GetProperty("complaints")[0].GetProperty("decision").GetString().ShouldBe("Hidden");

        // It can be hidden again, for a new complaint only.
        await _forum.Admin.DecideAsync(reply).ShouldBeAsync("Community.NothingToDecide");
        _forum.Clock.Advance(TimeSpan.FromMinutes(1));
        await _forum.HideAsync(reply);
        var again = (await _forum.Admin.ComplaintsAsync("?tab=Hidden")).GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        again.GetProperty("complaints").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task A_hidden_topic_should_come_back_pinned()
    {
        var topic = await _murad.Http.TopicAsync();
        await _forum.Admin.PinAsync(topic).ShouldBeAsync("NoContent");
        await _forum.HideAsync(topic);
        (await _samir.Http.ListAsync()).GetProperty("total").GetInt32().ShouldBe(0);

        await _forum.Admin.ShowAsync(topic).ShouldBeAsync("NoContent");

        (await _samir.Http.ListAsync()).GetProperty("items")[0].GetProperty("isPinned").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_ban_should_stop_topics_and_replies_for_14_days_and_nothing_else()
    {
        var topic = await _murad.Http.TopicAsync();
        var reply = await _ceyhun.Http.ReplyAsync(topic);

        await _forum.HideAsync(reply, "HideAndBan");

        var until = _forum.Now.AddDays(14);
        var refused = await _ceyhun.Http.PostReplyAsync(topic);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var error = JsonDocument.Parse(await refused.Content.ReadAsStringAsync()).RootElement;
        TextOf(error, "code").ShouldBe("Community.WritingBanned");
        error.GetProperty("until").GetDateTimeOffset().ShouldBe(until);
        await _ceyhun.Http.PostTopicAsync().ShouldBeAsync("Community.WritingBanned");
        await _ceyhun.Http.LikeAsync(topic).ShouldBeAsync("NoContent");
        await _ceyhun.Http.ComplainAsync(topic).ShouldBeAsync("NoContent");
        (await _ceyhun.Http.StartAsync()).GetProperty("writingBannedUntil").GetDateTimeOffset().ShouldBe(until);
        (await _ceyhun.Http.ReadAsync(topic)).GetProperty("writingBannedUntil").GetDateTimeOffset().ShouldBe(until);
        (await _murad.Http.StartAsync()).GetProperty("writingBannedUntil").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _forum.Admin.MessageAsync(reply)).GetProperty("authorPast").GetProperty("writingBannedUntil").GetDateTimeOffset().ShouldBe(until);
        (await _forum.LogAsync()).ShouldBe("MessageHidden: Insult 1 | WritingBanned: until 2039-03-15 08:00:00Z");

        _forum.Clock.Advance(TimeSpan.FromDays(14) - TimeSpan.FromSeconds(1));
        await _ceyhun.Http.PostReplyAsync(topic).ShouldBeAsync("Community.WritingBanned");
        _forum.Clock.Advance(TimeSpan.FromSeconds(1));
        await _ceyhun.Http.PostReplyAsync(topic).ShouldBeAsync("Created");
        await _forum.Admin.LiftBanAsync(_ceyhun.Id).ShouldBeAsync("Community.NotBanned");   // it is over
    }

    [Fact]
    public async Task Lifting_a_ban_should_let_the_player_write_at_once_and_leave_the_message_hidden()
    {
        var topic = await _murad.Http.TopicAsync();
        var reply = await _ceyhun.Http.ReplyAsync(topic);
        await _forum.HideAsync(reply, "HideAndBan");
        await _forum.Admin.ShowAsync(reply).ShouldBeAsync("NoContent");
        await _ceyhun.Http.PostReplyAsync(topic).ShouldBeAsync("Community.WritingBanned");   // showing does not end the ban
        await _forum.HideAsync(reply);
        await _forum.Admin.LiftBanAsync(_ceyhun.Id, "x").ShouldBeAsync("Validation.Reason");
        await _forum.Admin.ShowAsync(reply, " ").ShouldBeAsync("Validation.Reason");

        await _forum.Admin.LiftBanAsync(_ceyhun.Id).ShouldBeAsync("NoContent");

        await _ceyhun.Http.PostReplyAsync(topic).ShouldBeAsync("Created");
        (await _ceyhun.Http.StartAsync()).GetProperty("writingBannedUntil").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _samir.Http.ReadAsync(topic)).GetProperty("replies").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == reply)
            .GetProperty("isHidden").GetBoolean().ShouldBeTrue();
        await _forum.Admin.LiftBanAsync(_murad.Id).ShouldBeAsync("Community.NotBanned");
        (await _forum.LogAsync()).ShouldBe(
            "MessageHidden: Insult 1 | WritingBanned: until 2039-03-15 08:00:00Z | MessageShown: Səhvən gizlədilib; hidden since 2039-03-01 08:00:00Z"
            + " | MessageHidden: Insult 1 | WritingBanLifted: Üzr istədi; until 2039-03-15 08:00:00Z");
    }

    [Fact]
    public async Task Two_admins_at_once_should_give_one_outcome()
    {
        var (first, second) = (_forum.Admin, _forum.AnotherAdmin());
        for (var round = 0; round < 5; round++)
        {
            var writer = await _forum.PlayerAsync();
            var topic = await writer.Http.TopicAsync();
            await _murad.Http.ComplainAsync(topic);

            (await TogetherAsync(() => first.DecideAsync(topic, "HideAndBan"), () => second.DecideAsync(topic, "Reject"),
                    () => first.DecideAsync(topic, "Reject"), () => second.DecideAsync(topic, "HideAndBan")))
                .ShouldBe(["Community.NothingToDecide", "Community.NothingToDecide", "Community.NothingToDecide", "NoContent"]);

            // What the one decision says is what happened: hidden, banned and logged together, or none of it.
            var isHidden = (await _samir.Http.ReadAsync(topic)).GetProperty("isHidden").GetBoolean();
            (await writer.Http.StartAsync()).GetProperty("writingBannedUntil").ValueKind.ShouldBe(isHidden ? JsonValueKind.String : JsonValueKind.Null);
            (await LinesOfAsync(topic)).ShouldBe(isHidden ? "MessageHidden WritingBanned" : "ComplaintsRejected");
            if (!isHidden)
            {
                await _forum.HideAsync(topic, "HideAndBan");
            }

            (await TogetherAsync(() => first.ShowAsync(topic), () => second.ShowAsync(topic), () => first.ShowAsync(topic)))
                .ShouldBe(["Community.NotHidden", "Community.NotHidden", "NoContent"]);
            (await TogetherAsync(() => first.LiftBanAsync(writer.Id), () => second.LiftBanAsync(writer.Id), () => first.LiftBanAsync(writer.Id)))
                .ShouldBe(["Community.NotBanned", "Community.NotBanned", "NoContent"]);
            (await _forum.ScalarAsync<long>($"SELECT count(*) FROM community.admin_actions WHERE player_id = '{writer.Id}' AND action IN ('MessageShown', 'WritingBanLifted')"))
                .ShouldBe(2);
        }
    }

    /// <summary>While an admin decides, others complain and the author writes: nothing is left open on a hidden message, nothing half-saved.</summary>
    [Fact]
    public async Task A_decision_should_not_miss_what_comes_at_the_same_moment()
    {
        var topic = await _murad.Http.TopicAsync();
        for (var round = 0; round < 5; round++)
        {
            var (writer, others) = (await _forum.PlayerAsync(), await _forum.PlayersAsync(4));
            var reply = await writer.Http.ReplyAsync(topic);
            await others[0].Http.ComplainAsync(reply);

            var codes = await ForumHarness.TogetherAsync(
            [
                () => _forum.Admin.DecideAsync(reply, "HideAndBan"),
                .. others.Skip(1).Select(o => (Func<Task<HttpResponseMessage>>)(() => o.Http.ComplainAsync(reply))),
                .. Enumerable.Repeat(() => writer.Http.PostReplyAsync(topic), 4),
            ]);

            codes.ShouldAllBe(c => c == "NoContent" || c == "Created" || c == "Community.MessageHidden" || c == "Community.WritingBanned");
            (await _forum.ScalarAsync<long>($"SELECT count(*) FROM community.messages WHERE author_id = '{writer.Id}'"))
                .ShouldBe(1 + codes.Count(c => c == "Created"));
            await writer.Http.PostReplyAsync(topic).ShouldBeAsync("Community.WritingBanned");
        }

        (await _forum.Admin.ComplaintsAsync()).GetProperty("openComplaints").GetInt32().ShouldBe(0);
    }

    /// <summary>The exact overlap: the message is being hidden while the call arrives. It waits, and then sees the message as hidden.</summary>
    [Theory]
    [InlineData("complaint")]
    [InlineData("reply")]
    public async Task What_comes_while_a_topic_is_being_hidden_should_wait_for_the_decision(string kind)
    {
        var topic = await _murad.Http.TopicAsync();
        await using var connection = await postgres.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(transaction, $"SELECT 1 FROM community.messages WHERE id = '{topic}' FOR UPDATE");
        await ExecuteAsync(transaction, $"UPDATE community.messages SET hidden_at = now() WHERE id = '{topic}'");

        var call = Task.Run(() => kind == "reply" ? _samir.Http.PostReplyAsync(topic) : _samir.Http.ComplainAsync(topic));
        await ShouldWaitAsync(call);
        await transaction.CommitAsync();

        (await CodeOf(await call)).ShouldBe(kind == "reply" ? "Community.TopicHidden" : "Community.MessageHidden");
    }

    /// <summary>The other way round: a complaint is being saved while the admin decides. The decision waits and closes it too.</summary>
    [Fact]
    public async Task A_decision_should_wait_for_a_complaint_that_is_being_saved()
    {
        var topic = await _ceyhun.Http.TopicAsync();
        await _murad.Http.ComplainAsync(topic);
        await using var connection = await postgres.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(transaction, $"SELECT 1 FROM community.messages WHERE id = '{topic}' FOR SHARE");
        await ExecuteAsync(
            transaction, $"INSERT INTO community.complaints (message_id, player_id, reason, at) VALUES ('{topic}', '{_samir.Id}', 'Insult', now())");

        var decision = Task.Run(() => _forum.Admin.DecideAsync(topic));
        await ShouldWaitAsync(decision);
        await transaction.CommitAsync();

        (await CodeOf(await decision)).ShouldBe("NoContent");
        (await _forum.Admin.ComplaintsAsync()).GetProperty("openComplaints").GetInt32().ShouldBe(0);
        (await _forum.LogAsync()).ShouldBe("MessageHidden: Insult 2");
    }

    [Fact]
    public async Task An_admin_should_not_decide_about_themselves()
    {
        var adminPlayer = await _forum.PlayerAsync();
        var admin = _forum.Api.ClientFor(adminPlayer.Id, Roles.Admin, Roles.Player);
        var own = await adminPlayer.Http.TopicAsync();
        await _murad.Http.ComplainAsync(own);
        var reported = await _ceyhun.Http.TopicAsync();
        await adminPlayer.Http.ComplainAsync(reported);
        await _murad.Http.ComplainAsync(reported);

        await admin.DecideAsync(own, "Reject").ShouldBeAsync("Community.OwnCase");
        await admin.DecideAsync(reported).ShouldBeAsync("Community.OwnCase");
        await _forum.Admin.DecideAsync(own, "HideAndBan").ShouldBeAsync("NoContent");
        await admin.ShowAsync(own).ShouldBeAsync("Community.OwnCase");
        await admin.LiftBanAsync(adminPlayer.Id).ShouldBeAsync("Community.OwnCase");
    }

    [Fact]
    public async Task A_section_should_have_at_most_three_pinned_topics()
    {
        var topics = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            topics.Add(await _murad.Http.TopicAsync());
        }

        (await ForumHarness.TogetherAsync(topics.Select(t => (Func<Task<HttpResponseMessage>>)(() => _forum.Admin.PinAsync(t)))))
            .ShouldBe(["Community.TooManyPinned", "Community.TooManyPinned", "NoContent", "NoContent", "NoContent"]);

        var pinned = (await _samir.Http.ListAsync()).GetProperty("items").EnumerateArray()
            .Where(t => t.GetProperty("isPinned").GetBoolean()).Select(t => t.GetProperty("id").GetGuid()).ToList();
        pinned.Count.ShouldBe(3);
        await _forum.Admin.PinAsync(pinned[0]).ShouldBeAsync("NoContent");   // a repeat, without a line in the log
        await _forum.Admin.PinAsync(await _samir.Http.TopicAsync(section: "About")).ShouldBeAsync("NoContent");   // another section
        await _forum.HideAsync(pinned[0]);
        var free = topics.Except(pinned).First();
        await _forum.Admin.PinAsync(free).ShouldBeAsync("Community.TooManyPinned");   // the hidden one can come back
        await _forum.Admin.UnpinAsync(pinned[0]).ShouldBeAsync("NoContent");
        await _forum.Admin.UnpinAsync(pinned[0]).ShouldBeAsync("NoContent");
        await _forum.Admin.PinAsync(pinned[0]).ShouldBeAsync("Community.TopicHidden");
        await _forum.Admin.PinAsync(free).ShouldBeAsync("NoContent");
        await _forum.Admin.PinAsync(Guid.NewGuid()).ShouldBeAsync("Community.TopicNotFound");
        (await _forum.ScalarAsync<string>("SELECT string_agg(action, ' ' ORDER BY xmin::text::bigint) FROM community.admin_actions"))
            .ShouldBe("TopicPinned TopicPinned TopicPinned TopicPinned MessageHidden TopicUnpinned TopicPinned");
    }

    [Theory]
    [InlineData("UPDATE community.admin_actions SET reason = 'x'")]
    [InlineData("DELETE FROM community.admin_actions")]
    [InlineData("TRUNCATE community.admin_actions")]
    public async Task The_log_should_be_append_only(string sql)
    {
        await _forum.HideAsync(await _ceyhun.Http.TopicAsync());

        (await Should.ThrowAsync<PostgresException>(() => _forum.ExecuteAsync(sql))).MessageText.ShouldContain("append-only");
        (await _forum.LogAsync()).ShouldBe("MessageHidden: Insult 1");
    }

    /// <summary>What a player sees of these topics, of the lists and of the start page, without the time of the answer.</summary>
    private async Task<string> SeenAsync(params Guid[] topics)
    {
        var paths = topics.Select(t => $"/topics/{t}").Concat(["", "/topics?section=Tactics", "/topics?section=Tactics&sort=Popular"]);
        var answers = new List<string>();
        foreach (var path in paths)
        {
            var json = JsonNode.Parse(await TextAsync(await _samir.Http.GetAsync(ForumCalls.Forum + path)))!.AsObject();
            json.Remove("serverTime");
            answers.Add(json.ToJsonString());
        }

        return string.Join('\n', answers);
    }

    private static async Task ExecuteAsync(NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, transaction.Connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Until a session of the forum waits for a lock. A call that ends instead has not waited.</summary>
    private async Task ShouldWaitAsync(Task call)
    {
        for (var i = 0; i < 200 && !call.IsCompleted; i++)
        {
            if (await _forum.ScalarAsync<long>("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE '%community.%'") > 0)
            {
                return;
            }

            await Task.Delay(50);
        }

        call.IsCompleted.ShouldBeFalse("the call did not wait for the lock");
    }

    private Task<string> LinesOfAsync(Guid messageId) => _forum.ScalarAsync<string>(
        $"SELECT string_agg(action, ' ' ORDER BY action) FROM community.admin_actions WHERE message_id = '{messageId}'");

    private static Task<List<string>> TogetherAsync(params Func<Task<HttpResponseMessage>>[] calls) => ForumHarness.TogetherAsync(calls);

    private static async Task<string> TextAsync(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(response.StatusCode.ToString());
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.ToJsonString(Relaxed);   // no \u escapes in the letters
    }

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
