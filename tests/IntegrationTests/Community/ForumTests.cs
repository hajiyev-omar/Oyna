using System.Net;
using System.Text.Json;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Community;

/// <summary>M-38 to M-41 for players. Reviews are in <see cref="ReviewTests"/>, admins in <see cref="ModerationTests"/>.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ForumTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ForumHarness _forum = null!;
    private TestPlayer _samir = null!;
    private TestPlayer _elvin = null!;

    public async Task InitializeAsync()
    {
        _forum = await ForumHarness.StartAsync(postgres);
        _samir = await _forum.PlayerAsync("Samir", 1410);
        _elvin = await _forum.PlayerAsync("Elvin", 1610);
    }

    public async Task DisposeAsync() => await _forum.DisposeAsync();

    [Fact]
    public async Task The_start_page_should_count_the_topics_of_all_sections()
    {
        await _samir.Http.TopicAsync(section: "Tactics");
        await _samir.Http.TopicAsync(section: "Search");
        var hidden = await _elvin.Http.TopicAsync(section: "Search");
        await _forum.HideAsync(hidden);

        var start = await _samir.Http.StartAsync();

        start.GetProperty("sections").EnumerateArray().Select(s => $"{TextOf(s, "section")} {TextOf(s, "topics")}")
            .ShouldBe(["Reviews 0", "Search 1", "Tactics 1", "About 0"]);
        start.GetProperty("popular").GetArrayLength().ShouldBe(0);
        start.GetProperty("writingBannedUntil").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _forum.Api.CreateClient().GetAsync(ForumCalls.Forum)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Popular_should_be_different_repliers_without_the_author_plus_likes_in_14_days()
    {
        var players = await _forum.PlayersAsync(4);
        var old = await _samir.Http.TopicAsync("Köhnə mövzu");
        foreach (var player in players)
        {
            await player.Http.LikeAsync(old).ShouldBeAsync("NoContent");
            await player.Http.ReplyAsync(old);
        }

        _forum.Clock.Advance(TimeSpan.FromDays(14) + TimeSpan.FromSeconds(1));   // its 8 points are over
        var talk = await _samir.Http.TopicAsync("Bir nəfər çox yazır");
        for (var i = 0; i < 4; i++)
        {
            await _elvin.Http.ReplyAsync(talk, $"Cavab {i}");   // one point together
            await _samir.Http.ReplyAsync(talk, $"Mən {i}");     // the author has none
        }

        var liked = await _samir.Http.TopicAsync("Bəyənilən mövzu");
        await players[0].Http.LikeAsync(liked);
        await players[1].Http.LikeAsync(liked);
        await players[1].Http.LikeAsync(await players[2].Http.ReplyAsync(liked));   // the reply counts, its like does not
        _forum.Clock.Advance(TimeSpan.FromMinutes(1));
        var newer = await _samir.Http.TopicAsync("Bir cavablı yeni mövzu");
        await _elvin.Http.ReplyAsync(newer);
        var hiddenReply = await players[3].Http.ReplyAsync(newer);
        await _forum.HideAsync(hiddenReply);
        await _samir.Http.TopicAsync("Heç kim baxmayıb");
        var pinned = await _samir.Http.TopicAsync("Sabitlənmiş mövzu");
        await players[0].Http.LikeAsync(pinned);
        await _forum.Admin.PinAsync(pinned).ShouldBeAsync("NoContent");

        var popular = (await _samir.Http.StartAsync()).GetProperty("popular");

        popular.EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ShouldBe([liked, newer, talk]);   // 3, then 1 and 1: the newer first
        popular[0].GetProperty("replies").GetInt32().ShouldBe(1);
        popular[0].GetProperty("likes").GetInt32().ShouldBe(2);
        popular[2].GetProperty("replies").GetInt32().ShouldBe(8);
        // The same rule in the section, where everything is listed.
        (await _samir.Http.ListAsync(sort: "Popular")).Ids().Take(4).ShouldBe([pinned, liked, newer, talk]);
    }

    [Fact]
    public async Task The_start_page_should_have_at_most_five_popular_topics()
    {
        for (var i = 0; i < 6; i++)
        {
            await _elvin.Http.LikeAsync(await (await _forum.PlayerAsync()).Http.TopicAsync()).ShouldBeAsync("NoContent");
        }

        (await _samir.Http.StartAsync()).GetProperty("popular").GetArrayLength().ShouldBe(5);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Popular")]
    public async Task Pages_should_have_every_topic_once_and_pinned_ones_first(string sort)
    {
        var topics = new List<Guid>();
        foreach (var author in await _forum.PlayersAsync(3))
        {
            for (var i = 0; i < 3; i++)
            {
                topics.Add(await author.Http.TopicAsync($"Mövzu {topics.Count}"));   // three at the same moment
            }

            _forum.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await _elvin.Http.LikeAsync(topics[4]);
        await _elvin.Http.TopicAsync(section: "About");
        await _forum.Admin.PinAsync(topics[0]);
        _forum.Clock.Advance(TimeSpan.FromMinutes(1));
        await _forum.Admin.PinAsync(topics[8]);

        var first = await _samir.Http.ListAsync(sort: sort, pageSize: 3);
        // Meanwhile somebody writes: the pages that are open do not lose or repeat a topic.
        _forum.Clock.Advance(TimeSpan.FromSeconds(1));
        await _elvin.Http.ReplyAsync(topics[1]);
        await _samir.Http.ReplyAsync(topics[1]);
        var seen = first.Ids().ToList();
        var pages = 1;
        for (var next = first.GetProperty("nextCursor"); next.ValueKind != JsonValueKind.Null; pages++)
        {
            var page = await _samir.Http.ListAsync(sort: sort, cursor: next.GetString(), pageSize: 3);
            seen.AddRange(page.Ids());
            next = page.GetProperty("nextCursor");
        }

        first.GetProperty("total").GetInt32().ShouldBe(9);
        first.GetProperty("items")[0].GetProperty("isPinned").GetBoolean().ShouldBeTrue();
        seen.Take(2).ShouldBe([topics[8], topics[0]]);   // the last pinned one first, both on top of the page of three
        first.Ids().Length.ShouldBe(5);
        pages.ShouldBe(3);
        seen.Count.ShouldBe(9);
        seen.Order().ShouldBe(topics.Order());
        if (sort == "Popular")
        {
            seen[2].ShouldBe(topics[4]);
        }
        else
        {
            seen.Skip(2).Take(2).Order().ShouldBe(topics.Skip(6).Take(2).Order());
        }
    }

    [Fact]
    public async Task A_topic_should_show_its_replies_oldest_first_with_quotes_and_the_mark_of_the_author()
    {
        const string html = "<script>alert('a')</script> 5 < 6 & \"dırnaq\"";
        var topic = await _samir.Http.TopicAsync("Yasamal Arena: yeni örtük?", html);
        var replies = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            replies.Add(await _elvin.Http.ReplyAsync(topic, i == 0 ? new string('ə', 150) : $"Cavab {i}"));
        }

        var last = await _samir.Http.ReplyAsync(topic, "Sağ ol", quotedId: replies[0]);
        await _elvin.Http.LikeAsync(topic);
        await _samir.Http.ComplainAsync(replies[1]).ShouldBeAsync("NoContent");

        var first = await _samir.Http.ReadAsync(topic, "?pageSize=4");
        var second = await _samir.Http.ReadAsync(topic, $"?pageSize=4&cursor={Uri.EscapeDataString(TextOf(first, "nextCursor"))}");

        TextOf(first, "title").ShouldBe("Yasamal Arena: yeni örtük?");
        first.GetProperty("replyCount").GetInt32().ShouldBe(6);
        TextOf(first.GetProperty("first"), "text").ShouldBe(html);
        TextOf(first.GetProperty("first").GetProperty("author"), "name").ShouldBe("Samir");
        first.GetProperty("first").GetProperty("author").GetProperty("rating").GetInt32().ShouldBe(1410);
        (first.GetProperty("first").GetProperty("likes").GetInt32(), first.GetProperty("first").GetProperty("isLiked").GetBoolean(),
            first.GetProperty("first").GetProperty("isMine").GetBoolean()).ShouldBe((1, false, true));
        (await _elvin.Http.ReadAsync(topic)).GetProperty("first").GetProperty("isLiked").GetBoolean().ShouldBeTrue();
        second.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
        JsonElement[] all = [.. first.GetProperty("replies").EnumerateArray(), .. second.GetProperty("replies").EnumerateArray()];
        all.Select(r => r.GetProperty("id").GetGuid()).Order().ShouldBe(replies.Append(last).Order());   // all at one moment: any order, once
        var mine = all.Single(r => r.GetProperty("id").GetGuid() == last);
        mine.GetProperty("isTopicAuthor").GetBoolean().ShouldBeTrue();
        mine.GetProperty("quote").GetProperty("messageId").GetGuid().ShouldBe(replies[0]);
        TextOf(mine.GetProperty("quote"), "author").ShouldBe("Elvin");
        TextOf(mine.GetProperty("quote"), "text").ShouldBe(new string('ə', 100));
        var reported = all.Single(r => r.GetProperty("id").GetGuid() == replies[1]);
        (reported.GetProperty("hasComplained").GetBoolean(), reported.GetProperty("isTopicAuthor").GetBoolean()).ShouldBe((true, false));

        _forum.Clock.Advance(TimeSpan.FromSeconds(1));
        var newest = await _elvin.Http.ReplyAsync(topic, "Ən son");
        (await _samir.Http.ReadAsync(topic)).GetProperty("replies").EnumerateArray().Last().GetProperty("id").GetGuid().ShouldBe(newest);
    }

    [Fact]
    public async Task A_new_player_should_have_no_rating_and_a_deleted_one_no_name()
    {
        var newcomer = await _forum.PlayerAsync("Yeni", rating: null);
        var topic = await newcomer.Http.TopicAsync();
        await _elvin.Http.ReplyAsync(topic, "Qalacaq mətn");
        await _samir.Http.ReplyAsync(topic, "Sitat", (await _samir.Http.ReadAsync(topic)).Ids("replies")[0]);
        await _samir.Http.ComplainAsync((await _samir.Http.ReadAsync(topic)).Ids("replies")[0]);
        var author = (await _samir.Http.ReadAsync(topic)).GetProperty("first").GetProperty("author");
        (author.GetProperty("rating").ValueKind, author.GetProperty("isNew").GetBoolean()).ShouldBe((JsonValueKind.Null, true));

        await _forum.ExecuteAsync($"DELETE FROM players.players WHERE id IN ('{newcomer.Id}', '{_elvin.Id}')");

        var view = await _samir.Http.ReadAsync(topic);
        view.GetProperty("first").GetProperty("author").ValueKind.ShouldBe(JsonValueKind.Null);
        view.GetProperty("first").GetProperty("isOfficial").GetBoolean().ShouldBeFalse();
        var reply = view.GetProperty("replies").EnumerateArray().Single(r => TextOf(r, "text") == "Qalacaq mətn");
        reply.GetProperty("author").ValueKind.ShouldBe(JsonValueKind.Null);
        view.GetProperty("replies").EnumerateArray().Single(r => TextOf(r, "text") == "Sitat")
            .GetProperty("quote").GetProperty("author").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _samir.Http.ListAsync()).GetProperty("items")[0].GetProperty("author").ValueKind.ShouldBe(JsonValueKind.Null);
        (await _forum.Admin.MessageAsync(reply.GetProperty("id").GetGuid())).GetProperty("message").GetProperty("author").ValueKind
            .ShouldBe(JsonValueKind.Null);
        await _elvin.Http.PostTopicAsync().ShouldBeAsync("Community.ProfileNotFound");
        await _elvin.Http.PostReplyAsync(topic).ShouldBeAsync("Community.ProfileNotFound");
        await _elvin.Http.LikeAsync(topic).ShouldBeAsync("Community.ProfileNotFound");
        await _elvin.Http.ComplainAsync(topic).ShouldBeAsync("Community.ProfileNotFound");
    }

    [Fact]
    public async Task Parallel_likes_of_one_player_should_be_one_like()
    {
        var topic = await _samir.Http.TopicAsync();

        (await ForumHarness.TogetherAsync(Enumerable.Repeat(() => _elvin.Http.LikeAsync(topic), 12))).ShouldAllBe(c => c == "NoContent");
        await _samir.Http.LikeAsync(topic);
        (await _samir.Http.ReadAsync(topic)).GetProperty("first").GetProperty("likes").GetInt32().ShouldBe(2);

        (await ForumHarness.TogetherAsync(Enumerable.Repeat(() => _elvin.Http.UnlikeAsync(topic), 4))).ShouldAllBe(c => c == "NoContent");
        (await _samir.Http.ReadAsync(topic)).GetProperty("first").GetProperty("likes").GetInt32().ShouldBe(1);
        await _elvin.Http.LikeAsync(Guid.NewGuid()).ShouldBeAsync("Community.MessageNotFound");
    }

    [Fact]
    public async Task The_same_request_should_make_one_topic_and_one_reply()
    {
        var requestId = Guid.NewGuid();
        var topics = await ForumHarness.TogetherAsync(
            Enumerable.Repeat(() => _samir.Http.PostTopicAsync("Bir dəfə", requestId: requestId), 8));
        topics.ShouldBe(["Created", .. Enumerable.Repeat("OK", 7)]);
        var topic = (await _samir.Http.ListAsync()).Ids().ShouldHaveSingleItem();
        (await JsonOf(await _samir.Http.PostTopicAsync("Bir dəfə", requestId: requestId))).GetProperty("id").GetGuid().ShouldBe(topic);
        await _samir.Http.PostTopicAsync("Başqa mövzu", requestId: requestId).ShouldBeAsync("Community.RequestIdReused");
        await _samir.Http.PostTopicAsync("Bir dəfə", section: "About", requestId: requestId).ShouldBeAsync("Community.RequestIdReused");
        await _samir.Http.PostReplyAsync(topic, requestId: requestId).ShouldBeAsync("Community.RequestIdReused");
        await _elvin.Http.PostTopicAsync("Bir dəfə", requestId: requestId).ShouldBeAsync("Created");   // the id of another player

        var replies = await ForumHarness.TogetherAsync(
            Enumerable.Repeat(() => _elvin.Http.PostReplyAsync(topic, "Salam", requestId: topic), 8));
        replies.ShouldBe(["Created", .. Enumerable.Repeat("OK", 7)]);
        (await _samir.Http.ReadAsync(topic)).GetProperty("replies").GetArrayLength().ShouldBe(1);
        await _elvin.Http.PostReplyAsync(topic, "Başqa", requestId: topic).ShouldBeAsync("Community.RequestIdReused");
    }

    [Fact]
    public async Task Wrong_data_should_be_refused_with_the_name_of_the_field()
    {
        var topic = await _samir.Http.TopicAsync();
        var other = await _samir.Http.TopicAsync();
        var elsewhere = await _samir.Http.ReplyAsync(other);

        await _samir.Http.PostTopicAsync("Qısa").ShouldBeAsync("Validation.Title");
        await _samir.Http.PostTopicAsync(new string('a', 101)).ShouldBeAsync("Validation.Title");
        await _samir.Http.PostTopicAsync(text: " \n ").ShouldBeAsync("Validation.Text");
        await _samir.Http.PostTopicAsync(text: new string('a', 2001)).ShouldBeAsync("Validation.Text");
        await _samir.Http.PostTopicAsync(text: "a\0b").ShouldBeAsync("Validation.Text");
        await _samir.Http.PostTopicAsync(section: "tactics").ShouldBeAsync("Validation.Section");
        await _samir.Http.PostTopicAsync(section: "1").ShouldBeAsync("Validation.Section");
        await _samir.Http.PostTopicAsync(complexId: Guid.NewGuid()).ShouldBeAsync("Validation.ComplexId");
        await _samir.Http.PostTopicAsync(section: "Reviews").ShouldBeAsync("Validation.ComplexId");
        await _samir.Http.PostTopicAsync(requestId: Guid.Empty).ShouldBeAsync("Validation.RequestId");
        await _samir.Http.PostReplyAsync(topic, "").ShouldBeAsync("Validation.Text");
        await _samir.Http.PostReplyAsync(Guid.NewGuid()).ShouldBeAsync("Community.TopicNotFound");
        await _samir.Http.PostReplyAsync(elsewhere).ShouldBeAsync("Community.TopicNotFound");   // the id of a reply
        await _samir.Http.PostReplyAsync(topic, quotedId: elsewhere).ShouldBeAsync("Community.MessageNotFound");
        await _samir.Http.GetAsync($"{ForumCalls.Forum}/topics/{elsewhere}").ShouldBeAsync("Community.TopicNotFound");
        foreach (var (query, field) in new[]
                 {
                     ("", "Section"), ("?section=X", "Section"), ("?section=About&sort=Old", "Sort"), ("?section=About&pageSize=51", "PageSize"),
                     ("?section=About&cursor=abc", "Cursor"), ("?section=About&sort=Popular&cursor=abc", "Cursor"),
                 })
        {
            await _samir.Http.GetAsync($"{ForumCalls.Forum}/topics{query}").ShouldBeAsync($"Validation.{field}");
        }

        await _samir.Http.GetAsync($"{ForumCalls.Forum}/topics/{topic}?cursor=abc").ShouldBeAsync("Validation.Cursor");
        await _samir.Http.GetAsync($"{ForumCalls.Forum}/topics/{topic}?pageSize=0").ShouldBeAsync("Validation.PageSize");
    }

    [Fact]
    public async Task Five_topics_a_day_should_be_the_limit_also_at_the_same_moment()
    {
        (await ForumHarness.TogetherAsync(Enumerable.Repeat(() => _samir.Http.PostTopicAsync(), 9)))
            .ShouldBe([.. Enumerable.Repeat("Community.DailyLimit", 4), .. Enumerable.Repeat("Created", 5)]);

        _forum.Clock.Advance(TimeSpan.FromHours(23));
        var refused = await _samir.Http.PostTopicAsync();
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromHours(1));
        await _elvin.Http.PostTopicAsync().ShouldBeAsync("Created");
        _forum.Clock.Advance(TimeSpan.FromHours(1));
        await _samir.Http.PostTopicAsync().ShouldBeAsync("Created");
    }

    [Fact]
    public async Task Fifty_replies_and_twenty_complaints_a_day_should_be_the_limit()
    {
        var topic = await _samir.Http.TopicAsync();
        (await ForumHarness.TogetherAsync(Enumerable.Repeat(() => _elvin.Http.PostReplyAsync(topic), 52)))
            .Count(c => c == "Created").ShouldBe(50);
        await _elvin.Http.PostTopicAsync().ShouldBeAsync("Created");   // counted apart
        var replies = (await _samir.Http.ReadAsync(topic, "?pageSize=50")).Ids("replies");

        (await ForumHarness.TogetherAsync(replies.Take(22).Select(r => (Func<Task<HttpResponseMessage>>)(() => _samir.Http.ComplainAsync(r)))))
            .ShouldBe([.. Enumerable.Repeat("Community.DailyLimit", 2), .. Enumerable.Repeat("NoContent", 20)]);
    }

    [Fact]
    public async Task Ten_posts_a_minute_should_be_the_limit_of_the_server()
    {
        await using var strict = await ForumHarness.StartAsync(postgres, limitPerMinute: null);
        var (author, writer) = (await strict.PlayerAsync(), await strict.PlayerAsync());
        var topic = await author.Http.TopicAsync();

        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 11; i++)
        {
            codes.Add((await writer.Http.PostReplyAsync(topic, $"Cavab {i}")).StatusCode);
        }

        codes.ShouldBe([.. Enumerable.Repeat(HttpStatusCode.Created, 10), HttpStatusCode.TooManyRequests]);
        (await author.Http.PostReplyAsync(topic)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_complaint_should_count_once_per_player_and_message()
    {
        var topic = await _samir.Http.TopicAsync();
        var reply = await _samir.Http.ReplyAsync(topic);

        (await ForumHarness.TogetherAsync(Enumerable.Repeat(() => _elvin.Http.ComplainAsync(reply), 8))).ShouldAllBe(c => c == "NoContent");
        (await _forum.ScalarAsync<long>("SELECT count(*) FROM community.complaints")).ShouldBe(1);
        await _elvin.Http.ComplainAsync(reply, "Advertising").ShouldBeAsync("Community.AlreadyComplained");
        await _elvin.Http.ComplainAsync(topic, "Advertising", "Reklamdır").ShouldBeAsync("NoContent");   // another message
        await _samir.Http.ComplainAsync(topic).ShouldBeAsync("Community.OwnMessage");
        await _elvin.Http.ComplainAsync(Guid.NewGuid()).ShouldBeAsync("Community.MessageNotFound");

        var another = await _forum.PlayerAsync();
        await another.Http.ComplainAsync(topic, "Other").ShouldBeAsync("Validation.Comment");
        await another.Http.ComplainAsync(topic, "Other", "ab").ShouldBeAsync("Validation.Comment");
        await another.Http.ComplainAsync(topic, "Boring").ShouldBeAsync("Validation.Reason");
        await another.Http.ComplainAsync(topic, "Other", " Mövzu təkrardır ").ShouldBeAsync("NoContent");

        var official = Guid.NewGuid();
        await _forum.ExecuteAsync($"""
            INSERT INTO community.topics (id, section, title, is_official, created_at) VALUES ('{official}', 'Reviews', 'Rəy yazma qaydaları', true, now());
            INSERT INTO community.messages (id, topic_id, text, created_at) VALUES ('{official}', '{official}', 'Qaydalar', now());
            """);
        await _elvin.Http.ComplainAsync(official).ShouldBeAsync("Community.OfficialMessage");
        await _elvin.Http.LikeAsync(official).ShouldBeAsync("NoContent");
        var first = (await _elvin.Http.ReadAsync(official)).GetProperty("first");
        (first.GetProperty("isOfficial").GetBoolean(), first.GetProperty("author").ValueKind, first.GetProperty("isTopicAuthor").GetBoolean())
            .ShouldBe((true, JsonValueKind.Null, false));
    }
}
