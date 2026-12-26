using System.Net;
using System.Net.Http.Headers;
using IntegrationTests.Fields;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Access.AccessHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Access;

/// <summary>The photo makes the ticket, and staff compare it: over the real file storage.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PhotoTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private readonly AccessHarness _harness = new(postgres, files.Settings);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task The_first_photo_should_make_the_ticket_good_also_just_before_the_match()
    {
        var player = await _harness.PlayerAsync(hasPhoto: false);
        var match = await _harness.MatchAsync();
        await JsonOf(await JoinAsync(player, match));
        await TicketViewAsync(player, match, "NoPhoto");
        _harness.OpenEntry(match);

        await JsonOf(await UploadAsync(player, 1));

        await TicketAsync(player, match);
        await ShouldFailAsync(await UploadAsync(player, 2), HttpStatusCode.Conflict, "Players.PhotoLocked");
    }

    [Fact]
    public async Task A_photo_should_be_locked_from_2_hours_before_a_match_until_its_end()
    {
        var player = await _harness.PlayerAsync(hasPhoto: false);
        await JsonOf(await UploadAsync(player, 1));
        var match = await _harness.MatchAsync(player);

        await UploadAt(match.Start.AddHours(-2).AddSeconds(-1), "OK");
        await UploadAt(match.Start.AddHours(-2), "Players.PhotoLocked");
        await UploadAt(match.Start.AddHours(1).AddSeconds(-1), "Players.PhotoLocked");
        await UploadAt(match.Start.AddHours(1), "OK");

        async Task UploadAt(DateTimeOffset now, string expected)
        {
            _harness.Matches.Clock.SetUtcNow(now);
            (await CodeOf(await UploadAsync(player, 3))).ShouldBe(expected);
        }
    }

    [Fact]
    public async Task Staff_should_see_photos_only_of_the_players_of_today_at_their_complex()
    {
        var staff = await _harness.StaffAsync();
        var player = await _harness.PlayerAsync(hasPhoto: false);
        var bytes = await UploadedAsync(player);
        var match = await _harness.MatchAsync(player);
        var stranger = await _harness.PlayerAsync(hasPhoto: false);
        await UploadedAsync(stranger);

        (await PhotoAsync(staff, player)).StatusCode.ShouldBe(HttpStatusCode.NotFound, "not today");
        _harness.OpenEntry(match);
        var photo = await PhotoAsync(staff, player);
        photo.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await photo.Content.ReadAsByteArrayAsync()).ShouldBe(bytes);
        photo.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await PhotoAsync(staff, stranger)).StatusCode.ShouldBe(HttpStatusCode.NotFound, "not in the match");
        (await PhotoAsync(await _harness.StrangerAsync(), player)).StatusCode.ShouldBe(HttpStatusCode.NotFound, "another complex");
        await JsonOf(await LeaveAsync(player, match));
        (await PhotoAsync(staff, player)).StatusCode.ShouldBe(HttpStatusCode.NotFound, "left");

        Task<HttpResponseMessage> PhotoAsync(TestStaff who, TestPlayer whose) =>
            who.Http.GetAsync($"{Scanner}/matches/{match.Id}/players/{whose.Id}/photo");
    }

    private static async Task<byte[]> UploadedAsync(TestPlayer player)
    {
        await JsonOf(await UploadAsync(player, 7));
        return Png(7);
    }

    private static Task<HttpResponseMessage> UploadAsync(TestPlayer player, byte mark)
    {
        var part = new ByteArrayContent(Png(mark));
        part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return player.Http.PutAsync("/api/v1/players/me/photo", new MultipartFormDataContent { { part, "file", "me.png" } });
    }

    private static byte[] Png(byte mark) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, mark, .. new byte[100]];
}
