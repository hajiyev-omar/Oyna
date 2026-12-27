using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using IntegrationTests.Bookings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace IntegrationTests.Fields;

/// <summary>
/// Finding a field over the real database, Bookings and Settings included. The database is shared: every test names its
/// complexes with its own mark and searches by it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FindFieldApiTests : IAsyncLifetime
{
    private const string Fields = "/api/v1/fields";
    private const string Friday = "2030-06-07";
    private static readonly TimeSpan BakuOffset = TimeSpan.FromHours(4);

    private readonly string _mark = Guid.NewGuid().ToString("N");
    private readonly FakeTimeProvider _clock = new(At(7, 12).ToUniversalTime());
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public FindFieldApiTests(PostgresFixture postgres)
    {
        _factory = new ApiFactory(postgres, clock: _clock, realFields: true);
        _client = _factory.CreateClient();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- the owner ----

    [Fact]
    public async Task An_owner_should_see_only_their_complexes_also_hidden_ones()
    {
        var arena = await AddAsync("Arena", "Nəsimi", fields: [Field("5x5", indoor: true, price: 6000), Field("7x7", indoor: false, price: 9000)],
            hiddenUntil: At(20, 12));
        await AddAsync("Bağ", "Xətai");
        var items = (await (await _factory.ClientFor(arena.OwnerId, Roles.Owner).GetAsync("/api/v1/owner/complexes"))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray().ToList();

        items.ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(arena.Id);
        items[0].GetProperty("fieldCount").GetInt32().ShouldBe(2);
        (await _factory.ClientFor(arena.OwnerId, Roles.Player).GetAsync("/api/v1/owner/complexes")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- search and filters ----

    [Fact]
    public async Task Each_filter_should_keep_only_its_fields()
    {
        var a = await AddAsync("Arena", "Nəsimi", amenities: ["Shower", "Parking"],
            fields: [Field("5x5", indoor: true, price: 6000), Field("7x7", indoor: false, price: 9000)]);
        var b = await AddAsync("Bağ", "Xətai", amenities: ["Shower"], fields: [Field("5x5", indoor: false, price: 4000)]);
        var (a5, a7, b5) = (Ids(a)[0], Ids(a)[1], Ids(b)[0]);

        (await FoundAsync()).ShouldBe([a5, a7, b5]);
        (await FoundAsync("&format=5x5")).ShouldBe([a5, b5]);
        (await FoundAsync("&indoor=true")).ShouldBe([a5]);
        (await FoundAsync("&indoor=false")).ShouldBe([a7, b5]);
        (await FoundAsync("&amenities=Shower&amenities=Parking")).ShouldBe([a5, a7]);
        (await FoundAsync("&priceFromMinor=4001&priceToMinor=6000")).ShouldBe([a5]);
        (await FoundAsync("&priceFromMinor=6001")).ShouldBe([a7]);
        (await FoundAsync("&priceToMinor=4000")).ShouldBe([b5]);
        (await FoundAsync($"&complexId={b.Id}")).ShouldBe([b5]);
        (await FoundAsync("&format=5x5&indoor=false&amenities=Shower&priceToMinor=5000")).ShouldBe([b5]);
    }

    [Fact]
    public async Task Search_should_look_in_the_name_and_the_district_without_accents()
    {
        var byName = await AddAsync("Gənclik", "Yasamal");
        var byDistrict = await AddAsync("Arena", $"Nərimanov {_mark}", marked: false);

        (await IdsAsync($"{Fields}?pageSize=100&search={Uri.EscapeDataString($"GENCLIK {_mark}")}")).ShouldBe(Ids(byName));
        (await IdsAsync($"{Fields}?pageSize=100&search={Uri.EscapeDataString($"nerimanov {_mark}")}")).ShouldBe(Ids(byDistrict));
        (await IdsAsync($"{Fields}?search=%25{_mark}")).ShouldBeEmpty("% is a plain character");
    }

    [Fact]
    public async Task The_order_should_be_by_distance_with_a_location_and_by_district_without()
    {
        var far = await AddAsync("A", "Binəqədi", latitude: 40.47, longitude: 49.80);
        var near = await AddAsync("Z", "Yasamal", latitude: 40.39, longitude: 49.80);
        var middle = await AddAsync("B", "Şuşa", latitude: 40.42, longitude: 49.80);

        (await FoundAsync()).ShouldBe([Ids(far)[0], Ids(middle)[0], Ids(near)[0]], "Ş sorts as s");
        (await ItemsAsync()).ShouldAllBe(i => i.GetProperty("distanceMeters").ValueKind == JsonValueKind.Null);

        var items = await ItemsAsync("&latitude=40.38&longitude=49.80");
        items.Select(IdOf).ShouldBe([Ids(near)[0], Ids(middle)[0], Ids(far)[0]]);
        // 0.01 degree of latitude is about 1110 m.
        items[0].GetProperty("distanceMeters").GetInt32().ShouldBeInRange(1105, 1115);
        items[2].GetProperty("distanceMeters").GetInt32().ShouldBeInRange(9950, 10030);
    }

    [Fact]
    public async Task Pages_should_not_repeat_or_lose_fields_and_the_total_should_count_all()
    {
        // The same district, name and place: only the ids are left to order by.
        for (var i = 0; i < 3; i++)
        {
            await AddAsync("Same", "Yasamal", fields: [Field(), Field()]);
        }

        var seen = new List<Guid>();
        for (var page = 1; page <= 4; page++)
        {
            var body = await JsonOf(await _client.GetAsync(
                $"{Fields}?search={_mark}&latitude=40.4&longitude=49.8&pageSize=2&page={page}"));
            body.GetProperty("total").GetInt32().ShouldBe(6);
            seen.AddRange(body.GetProperty("items").EnumerateArray().Select(IdOf));
        }

        seen.Count.ShouldBe(6);
        seen.ShouldBeUnique();
    }

    [Theory]
    [InlineData("date=2030-06-05", "Date")]
    [InlineData("date=2030-08-07", "Date")]
    [InlineData("date=07.06.2030", "Date")]
    [InlineData("from=18:00&to=20:00", "Date")]
    [InlineData("date=2030-06-07&to=20:00", "From")]
    [InlineData("date=2030-06-07&from=18:10&to=20:00", "From")]
    [InlineData("date=2030-06-07&from=18:00", "To")]
    [InlineData("date=2030-06-07&from=18:00&to=17:00", "To")]
    [InlineData("format=9x9", "Format")]
    [InlineData("priceFromMinor=-1", "PriceFromMinor")]
    [InlineData("priceFromMinor=500&priceToMinor=400", "PriceToMinor")]
    [InlineData("amenities=Shower&amenities=Pool", "Amenities")]
    [InlineData("latitude=40", "Longitude")]
    [InlineData("longitude=49", "Latitude")]
    [InlineData("latitude=NaN&longitude=49", "Latitude")]
    public async Task Wrong_parameters_should_be_refused_by_the_list_and_the_map(string query, string property)
    {
        foreach (var url in new[] { $"{Fields}?{query}", $"{Fields}/map?{query}" })
        {
            var response = await _client.GetAsync(url);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await JsonOf(response)).GetProperty("code").GetString().ShouldBe($"Validation.{property}");
        }
    }

    // ---- hours ----

    [Fact]
    public async Task A_day_should_start_after_the_lead_time_and_go_past_midnight()
    {
        var field = Ids(await AddAsync("Arena", "Yasamal", opens: "10:00", closes: "04:00"))[0];

        // 12:00 now, 60 minutes of lead.
        var day = await DayAsync(field, Friday);
        day.GetProperty("timeZone").GetString().ShouldBe("Asia/Baku");
        day.GetProperty("freeCancellationHours").GetInt32().ShouldBe(24);
        day.GetProperty("serverTime").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow());
        var hours = HoursOf(day);
        (hours[0].Time, hours[^1].Time).ShouldBe(("13:00", "03:00"));
        hours[0].StartsAt.ShouldBe(At(7, 13));
        hours[^1].StartsAt.ShouldBe(At(8, 3));
        hours.ShouldAllBe(h => h.Status == "Free" && h.Price == 6000);

        // Saturday 01:00: the night of Friday, now yesterday, is still open.
        _clock.Advance(TimeSpan.FromHours(13));
        HoursOf(await DayAsync(field, Friday)).Select(h => h.Time).ShouldBe(["02:00", "02:30", "03:00"]);
        HoursOf(await DayAsync(field, "2030-06-08"))[0].StartsAt.ShouldBe(At(8, 10));
        _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        HoursOf(await DayAsync(field, Friday)).ShouldBeEmpty();

        (await CodeOf(await _client.GetAsync($"{Fields}/{field}/hours"))).ShouldBe("Validation.Date");
        (await CodeOf(await _client.GetAsync($"{Fields}/{Guid.NewGuid()}/hours?date={Friday}"))).ShouldBe("Fields.FieldNotFound");
    }

    [Fact]
    public async Task A_held_slot_should_be_taken_and_free_again_when_the_hold_is_over()
    {
        var field = Ids(await AddAsync("Arena", "Yasamal"))[0];
        (await StatusAsync(field, "20:00")).ShouldBe("Free");

        // Two players saw the same free hour. The second one is late.
        (await HoldAsync(field, At(7, 20))).StatusCode.ShouldBe(HttpStatusCode.Created);
        var late = await HoldAsync(field, At(7, 20));
        late.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(late)).ShouldBe("Bookings.SlotTaken");

        HoursOf(await DayAsync(field, Friday)).Where(h => h.Status == "Taken").Select(h => h.Time)
            .ShouldBe(["19:30", "20:00", "20:30"]);

        // Before the timer: the state may still be Held, the hour is free and can be held.
        _clock.Advance(TimeSpan.FromMinutes(10));
        (await StatusAsync(field, "20:00")).ShouldBe("Free");
        (await HoldAsync(field, At(7, 20))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Every_free_start_should_be_accepted_by_the_hold()
    {
        var field = Ids(await AddAsync("Arena", "Yasamal", opens: "21:00", closes: "02:00"))[0];
        (await HoldAsync(field, At(7, 22))).StatusCode.ShouldBe(HttpStatusCode.Created);

        var free = HoursOf(await DayAsync(field, Friday)).Where(h => h.Status == "Free").ToList();

        free.Select(h => h.Time).ShouldBe(["21:00", "23:00", "23:30", "00:00", "00:30", "01:00"]);
        foreach (var hour in free.Where(h => h.Time.EndsWith(":00", StringComparison.Ordinal)))
        {
            var hold = await HoldAsync(field, hour.StartsAt);
            hold.StatusCode.ShouldBe(HttpStatusCode.Created, hour.Time);
            (await JsonOf(hold)).GetProperty("priceMinor").GetInt64().ShouldBe(hour.Price);
        }

        HoursOf(await DayAsync(field, Friday)).ShouldAllBe(h => h.Status == "Taken");
    }

    [Fact]
    public async Task The_hold_should_end_on_the_same_day_as_the_search()
    {
        var field = Ids(await AddAsync("Arena", "Yasamal", opens: "10:00", closes: "02:00"))[0];

        // 7 June + 60 days. The last start of that day is 01:00 of 7 August.
        var last = HoursOf(await DayAsync(field, "2030-08-06"))[^1];
        (await CodeOf(await _client.GetAsync($"{Fields}/{field}/hours?date=2030-08-07"))).ShouldBe("Validation.Date");
        (await HoldAsync(field, last.StartsAt)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var nextDay = last.StartsAt.AddHours(9);
        var refused = await HoldAsync(field, nextDay);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(refused)).ShouldBe("Bookings.TooFarAhead");

        _clock.Advance(TimeSpan.FromHours(12));   // midnight in Baku
        (await HoldAsync(field, nextDay)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task With_a_date_only_fields_with_a_matching_free_hour_should_be_found()
    {
        var complex = await AddAsync("Arena", "Yasamal", opens: "18:00", closes: "02:00",
            fields: [Field(price: 6000), Field(price: 8000)]);
        var (cheap, dear) = (Ids(complex)[0], Ids(complex)[1]);
        (await HoldAsync(cheap, At(7, 18), hours: 2)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await FoundAsync($"&date={Friday}")).ShouldBe([cheap, dear]);
        (await FoundAsync($"&date={Friday}&from=18:00&to=20:00")).ShouldBe([dear]);
        (await FoundAsync($"&date={Friday}&from=18:00&to=20:30")).ShouldBe([dear], "half an hour is not enough");
        (await FoundAsync($"&date={Friday}&from=18:00&to=21:00")).ShouldBe([cheap, dear]);
        (await FoundAsync($"&date={Friday}&from=00:00&to=02:00")).ShouldBe([cheap, dear], "the night of Friday");
        (await FoundAsync($"&date={Friday}&from=18:00&to=20:00&priceToMinor=7000")).ShouldBeEmpty();

        var item = (await ItemsAsync($"&date={Friday}&from=20:00&to=21:00"))[0];
        IdOf(item).ShouldBe(cheap);
        item.GetProperty("hours").EnumerateArray().Count(h => h.GetProperty("status").GetString() == "Taken")
            .ShouldBe(4, "the whole day comes, also what is outside the filter");
        (await ItemsAsync())[0].GetProperty("hours").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    // ---- map and hiding ----

    [Fact]
    public async Task The_map_should_have_one_point_per_complex_with_the_lowest_matching_price()
    {
        var two = await AddAsync("Two", "Yasamal", latitude: 40.39, longitude: 49.81,
            fields: [Field(price: 9000), Field("7x7", price: 7000)]);
        var one = await AddAsync("One", "Nəsimi", latitude: 40.45);

        var points = await PointsAsync("&latitude=40.38&longitude=49.81");
        points.Select(p => p.GetProperty("complexId").GetGuid()).ShouldBe([two.Id, one.Id]);
        points[0].GetProperty("latitude").GetDouble().ShouldBe(40.39, 1e-6);
        points[0].GetProperty("longitude").GetDouble().ShouldBe(49.81, 1e-6);
        points[0].GetProperty("distanceMeters").GetInt32().ShouldBeInRange(1105, 1115);
        points[0].GetProperty("priceFromMinor").GetInt64().ShouldBe(7000);
        points[0].GetProperty("fieldIds").EnumerateArray().Select(f => f.GetGuid()).ShouldBe(Ids(two));

        var small = (await PointsAsync($"&format=5x5&date={Friday}")).Single(p => p.GetProperty("complexId").GetGuid() == two.Id);
        small.GetProperty("priceFromMinor").GetInt64().ShouldBe(9000);
        small.GetProperty("fieldIds").EnumerateArray().Select(f => f.GetGuid()).ShouldBe([Ids(two)[0]]);
    }

    [Fact]
    public async Task A_hidden_complex_should_appear_nowhere_until_its_term_ends()
    {
        var complex = await AddAsync("Arena", "Yasamal", hiddenUntil: At(8, 12));
        var hours = $"{Fields}/{Ids(complex)[0]}/hours?date=2030-06-09";

        (await FoundAsync()).ShouldBeEmpty();
        (await FoundAsync("&date=2030-06-09")).ShouldBeEmpty();
        (await FoundAsync($"&complexId={complex.Id}")).ShouldBeEmpty();
        (await PointsAsync()).ShouldBeEmpty();
        (await CodeOf(await _client.GetAsync(hours))).ShouldBe("Fields.FieldNotFound");

        _clock.Advance(TimeSpan.FromDays(1));
        (await FoundAsync("&date=2030-06-09")).ShouldBe(Ids(complex));
        (await PointsAsync()).Length.ShouldBe(1);
        (await _client.GetAsync(hours)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- helpers ----

    /// <summary>June 2030 in Baku; the 7th is a Friday.</summary>
    /// <summary>The match tests use a stand-in for Fields, so the way from a real field to a match is here.</summary>
    [Fact]
    public async Task A_match_on_a_real_field_should_carry_its_name_its_place_and_its_price()
    {
        var complex = await AddAsync("Arena", "Nəsimi", fields: [Field("7x7", indoor: false, price: 9000)]);
        var fieldId = Ids(complex)[0];
        var player = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        (await player.PostAsJsonAsync("/api/v1/players/me", new { name = "Test", position = "Forward", district = "Yasamal", experience = "Regular" }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        var start = At(9, 19);
        var hold = await JsonOf(await player.PostAsJsonAsync("/api/v1/bookings/holds",
            new { requestId = Guid.NewGuid(), fieldId, startsAt = start, endsAt = start.AddHours(1) }));

        var response = await player.PostAsJsonAsync("/api/v1/matches",
            new { requestId = Guid.NewGuid(), bookingId = hold.GetProperty("bookingId").GetGuid(), access = "Open" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var match = await JsonOf(response);
        (match.GetProperty("capacity").GetInt32(), match.GetProperty("priceMinor").GetInt64()).ShouldBe((14, 9000));
        var field = match.GetProperty("field");
        (field.GetProperty("complexName").GetString(), field.GetProperty("district").GetString(), field.GetProperty("format").GetString())
            .ShouldBe((complex.Name, "Nəsimi", "7x7"));
        (field.GetProperty("latitude").GetDouble(), field.GetProperty("longitude").GetDouble())
            .ShouldBe((complex.Location.Y, complex.Location.X));
    }

    // ---- the facade for championships ----

    [Fact]
    public async Task A_complex_should_be_full_only_when_all_its_fields_of_the_format_are_taken()
    {
        var arena = await AddAsync("Arena", "Nəsimi", fields: [Field("5x5"), Field("5x5"), Field("7x7")]);
        var hidden = await AddAsync("Bağ", "Xətai", fields: [Field("7x7")], hiddenUntil: At(20, 12));
        await TakenAsync(Ids(arena)[0], At(8, 18), hours: 4);
        await TakenAsync(Ids(arena)[1], At(8, 19), hours: 3);
        await TakenAsync(Ids(arena)[2], At(9, 18));

        var load = await LoadAsync(new DateOnly(2030, 6, 1), new DateOnly(2030, 9, 30), arena.Id, hidden.Id, Guid.NewGuid());

        load.CheckedUntil.ShouldBe(new DateOnly(2030, 8, 6));   // 60 days, as far as a hold reaches
        load.Complexes.Select(c => (c.Id, c.IsHidden, c.HasField)).ShouldBe([(arena.Id, false, true), (hidden.Id, true, false)]);
        load.Complexes[0].Periods.ShouldBe([new FullPeriod(new DateOnly(2030, 6, 8), At(8, 19).ToUniversalTime(), At(8, 22).ToUniversalTime())]);
        load.Complexes[1].Periods.ShouldBeEmpty();

        (await LoadAsync(new DateOnly(2030, 6, 9), new DateOnly(2030, 6, 10), arena.Id)).Complexes.ShouldHaveSingleItem().Periods.ShouldBeEmpty();
        (await LoadAsync(new DateOnly(2030, 6, 1), new DateOnly(2030, 6, 6), arena.Id)).CheckedUntil.ShouldBeNull();
        (await LoadAsync(new DateOnly(2030, 9, 1), new DateOnly(2030, 9, 6), arena.Id)).CheckedUntil.ShouldBeNull();
    }

    private async Task TakenAsync(Guid fieldId, DateTimeOffset start, int hours = 1) =>
        (await HoldAsync(fieldId, start, hours)).StatusCode.ShouldBe(HttpStatusCode.Created);

    private async Task<ComplexLoad> LoadAsync(DateOnly from, DateOnly to, params Guid[] complexIds)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFieldsQueries>().GetLoadAsync(complexIds, "5x5", from, to, CancellationToken.None);
    }

    private static DateTimeOffset At(int day, int hour) => new(2030, 6, day, hour, 0, 0, BakuOffset);

    private static FieldForm Field(string format = "5x5", bool indoor = true, long price = 6000) =>
        new("№", format, "ArtificialGrass", indoor, 40, 20, price);

    private static Guid[] Ids(Complex complex) => [.. complex.Fields.Select(f => f.Id)];

    private async Task<Complex> AddAsync(
        string name, string district, double latitude = 40.4, double longitude = 49.8, string opens = "10:00",
        string closes = "24:00", string[]? amenities = null, FieldForm[]? fields = null, bool marked = true,
        DateTimeOffset? hiddenUntil = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FieldsDbContext>();
        var complex = Complex.Create(Guid.NewGuid(), Guid.NewGuid(), null, new ApplicationForm(
            "Test MMC", "1400000001", "Test", marked ? $"{name} {_mark}" : name, "Test küç. 1", district,
            latitude, longitude, amenities ?? [], opens, closes, fields ?? [Field()]), _clock.GetUtcNow());
        if (hiddenUntil is { } until)
        {
            complex.Hide("Checked by the test", until.ToUniversalTime(), _clock.GetUtcNow());
        }

        db.Complexes.Add(complex);
        await db.SaveChangesAsync();
        return complex;
    }

    private async Task<HttpResponseMessage> HoldAsync(Guid fieldId, DateTimeOffset start, int hours = 1) =>
        await _factory.ClientFor(Guid.NewGuid(), Roles.Player).PostAsJsonAsync("/api/v1/bookings/holds",
            new { requestId = Guid.NewGuid(), fieldId, startsAt = start, endsAt = start.AddHours(hours) });

    private async Task<JsonElement> DayAsync(Guid fieldId, string date)
    {
        var response = await _client.GetAsync($"{Fields}/{fieldId}/hours?date={date}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await JsonOf(response);
    }

    private async Task<string> StatusAsync(Guid fieldId, string time) =>
        HoursOf(await DayAsync(fieldId, Friday)).Single(h => h.Time == time).Status;

    private static List<(DateTimeOffset StartsAt, string Time, long Price, string Status)> HoursOf(JsonElement day) =>
        [.. day.GetProperty("hours").EnumerateArray().Select(h => (
            h.GetProperty("startsAt").GetDateTimeOffset(),
            h.GetProperty("time").GetString()!,
            h.GetProperty("priceMinor").GetInt64(),
            h.GetProperty("status").GetString()!))];

    private async Task<Guid[]> FoundAsync(string filters = "") => [.. (await ItemsAsync(filters)).Select(IdOf)];

    private Task<JsonElement[]> ItemsAsync(string filters = "") =>
        ListAsync($"{Fields}?pageSize=100&search={_mark}{filters}", "items");

    private Task<JsonElement[]> PointsAsync(string filters = "") => ListAsync($"{Fields}/map?search={_mark}{filters}", "points");

    private async Task<Guid[]> IdsAsync(string url) => [.. (await ListAsync(url, "items")).Select(IdOf)];

    private async Task<JsonElement[]> ListAsync(string url, string property)
    {
        var response = await _client.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, string.Create(CultureInfo.InvariantCulture, $"{url} {string.Join("; ", _factory.Errors)}"));
        return [.. (await JsonOf(response)).GetProperty(property).EnumerateArray()];
    }

    private static Guid IdOf(JsonElement item) => item.GetProperty("id").GetGuid();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> CodeOf(HttpResponseMessage response) =>
        (await JsonOf(response)).GetProperty("code").GetString();
}
