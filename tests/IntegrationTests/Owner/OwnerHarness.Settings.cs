using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Owner;

/// <summary>O-07 to O-09 and the admin's side of them.</summary>
internal sealed partial class OwnerHarness
{
    public const string Changes = "/api/v1/admin/complex-changes";

    public static readonly string[] Week = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    public string SettingsUrl => $"{Panel}/complexes/{Complex.Id}/settings";

    public async Task<JsonElement> SettingsAsync() => await JsonOf(await Owner.GetAsync(SettingsUrl));

    /// <summary>The form as the app fills it: a waiting change goes before what players see.</summary>
    public async Task<JsonObject> FormAsync(params (string Name, object? Value)[] change)
    {
        var settings = JsonNode.Parse((await SettingsAsync()).GetRawText())!;
        var look = settings["waitingChange"] ?? settings["visible"]!;
        var form = new JsonObject { ["version"] = settings["version"]!.DeepClone(), ["amenities"] = settings["amenities"]!.DeepClone(), ["hours"] = settings["hours"]!.DeepClone() };
        foreach (var part in new[] { "name", "address", "district", "latitude", "longitude", "photoIds" })
        {
            form[part] = look[part]!.DeepClone();
        }

        foreach (var (name, value) in change)
        {
            form[name] = JsonSerializer.SerializeToNode(value);
        }

        return form;
    }

    public Task<HttpResponseMessage> PutSettingsAsync(JsonObject form, HttpClient? who = null) => (who ?? Owner).PutAsJsonAsync(SettingsUrl, form);

    public async Task<JsonElement> SaveAsync(params (string Name, object? Value)[] change) =>
        await JsonOf(await PutSettingsAsync(await FormAsync(change)));

    public static object Hours(string opensAt, string closesAt, params string[] closed) =>
        Week.Except(closed).Select(day => new { day, opensAt, closesAt }).ToArray();

    /// <summary>The id of the waiting change.</summary>
    public async Task<Guid> ChangeAsync(params (string Name, object? Value)[] change) =>
        (await SaveAsync(change)).GetProperty("waitingChange").GetProperty("id").GetGuid();

    public Task<HttpResponseMessage> ApproveAsync(Guid changeId, HttpClient? admin = null) => (admin ?? Admin).PostAsync($"{Changes}/{changeId}/approve", null);

    public Task<HttpResponseMessage> RejectAsync(Guid changeId, string reason = "Şəkillər aydın deyil", HttpClient? admin = null) =>
        (admin ?? Admin).PostAsJsonAsync($"{Changes}/{changeId}/reject", new { reason });

    public async Task<HttpResponseMessage> UploadAsync(byte[] content, HttpClient? who = null)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return await (who ?? Owner).PostAsync($"{Panel}/complexes/{Complex.Id}/photos", new MultipartFormDataContent { { part, "file", "photo" } });
    }

    // ---- fields ----

    public async Task<JsonObject> FieldFormAsync(Guid fieldId, params (string Name, object? Value)[] change)
    {
        var form = JsonNode.Parse((await JsonOf(await Owner.GetAsync($"{Panel}/fields/{fieldId}"))).GetRawText())!.AsObject();
        foreach (var (name, value) in change)
        {
            form[name] = JsonSerializer.SerializeToNode(value);
        }

        return form;
    }

    public Task<HttpResponseMessage> PutFieldAsync(Guid fieldId, JsonObject form, HttpClient? who = null) =>
        (who ?? Owner).PutAsJsonAsync($"{Panel}/fields/{fieldId}", form);

    public async Task<HttpResponseMessage> PutFieldAsync(Guid fieldId, params (string Name, object? Value)[] change) =>
        await PutFieldAsync(fieldId, await FieldFormAsync(fieldId, change));

    public Task<HttpResponseMessage> AddFieldAsync(
        HttpClient who, Guid? requestId = null, string name = "Meydança №3", string format = "5x5", string surface = "Rubber", int? length = 40) =>
        who.PostAsJsonAsync($"{Panel}/complexes/{Complex.Id}/fields", new
        {
            requestId = requestId ?? Guid.NewGuid(), name, format, surface, indoor = false, lengthMeters = length, widthMeters = 20,
        });

    // ---- prices ----

    public string PricesUrl => $"{Panel}/complexes/{Complex.Id}/prices";

    /// <summary>The grid of a field as the form of O-10 shows it, open hours only: "Monday 10:00-12:00 6000".</summary>
    public async Task<List<string>> GridAsync(Guid? field = null) =>
        [.. (await PricesAsync(field)).GetProperty("cells").EnumerateArray().Where(c => c.GetProperty("isOpen").GetBoolean())
            .Select(c => $"{TextOf(c, "day")} {TextOf(c, "from")}-{TextOf(c, "to")} {TextOf(c, "pricePerHourMinor")}")];

    /// <summary>Saves what the form shows, every price changed by <paramref name="change"/>.</summary>
    public Task SavePricesAsync(Func<long?, long?> change, Guid? field = null) => SavePricesAsync((_, price) => change(price), field);

    public async Task SavePricesAsync(Func<string, long?, long?> change, Guid? field = null)
    {
        var grid = await PricesAsync(field);
        var cells = grid.GetProperty("cells").EnumerateArray().Where(c => c.GetProperty("isOpen").GetBoolean()).Select(c => new
        {
            day = TextOf(c, "day"), from = TextOf(c, "from"), to = TextOf(c, "to"),
            pricePerHourMinor = change(TextOf(c, "from"), c.GetProperty("pricePerHourMinor") is { ValueKind: JsonValueKind.Number } price ? price.GetInt64() : null),
        });
        var version = grid.GetProperty("version").GetInt32();
        await JsonOf(await Owner.PutAsJsonAsync(PricesUrl, new { fields = new[] { new { fieldId = field ?? Field, version, cells } } }));
    }

    private async Task<JsonElement> PricesAsync(Guid? field) =>
        (await JsonOf(await Owner.GetAsync(PricesUrl))).GetProperty("fields").EnumerateArray()
            .Single(f => f.GetProperty("id").GetGuid() == (field ?? Field));

    // ---- races ----

    /// <summary>
    /// Both calls wait for the lock of the field, the first one in front. So the second has passed every check before the lock while the first
    /// was not saved yet.
    /// </summary>
    public async Task<(T First, TSecond Second)> QueuedAsync<T, TSecond>(Guid field, Func<Task<T>> first, Func<Task<TSecond>> second)
    {
        await using var connection = await Matches.Db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT pg_advisory_xact_lock(hashtext('field:{field}'))";
            await command.ExecuteNonQueryAsync();
        }

        var firstCall = first();
        await WaitersAsync(1);
        var secondCall = second();
        await WaitersAsync(2);
        await transaction.CommitAsync();
        return (await firstCall, await secondCall);

        async Task WaitersAsync(int count)
        {
            // Only this lock: hosts of other tests on the same server wait for their own ones.
            var waiting = $"""
                pg_locks WHERE locktype = 'advisory' AND NOT granted AND objsubid = 1
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND ((classid::bigint << 32) | objid::bigint) = hashtext('field:{field}')::bigint
                """;
            for (var i = 0; await CountAsync(waiting) < count; i++)
            {
                i.ShouldBeLessThan(400, $"{count} calls should wait for the field");
                await Task.Delay(25);
            }
        }
    }

    public async Task UntilAsync(Func<Task<bool>> condition, string what)
    {
        for (var i = 0; !await condition(); i++)
        {
            i.ShouldBeLessThan(400, what);
            await Task.Delay(25);
        }
    }

    /// <summary>What the owner did, in order; by name within one save.</summary>
    public Task<string> OwnerLogAsync() => Matches.ScalarAsync<string>(
        $"SELECT coalesce(string_agg(action, ', ' ORDER BY xmin::text::bigint, action), '') FROM fields.owner_actions WHERE complex_id = '{Complex.Id}'");
}
