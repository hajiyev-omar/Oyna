using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Fields.Data;
using Fields.Domain;
using IntegrationTests.Matches;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Owner;

/// <summary>
/// A real complex, open from 10:00 to 02:00, with two fields of 60 and 90 AZN an hour, its owner, manager and scanner, and the owner and the
/// manager of another complex. It is noon in Baku.
/// </summary>
/// <param name="settings">With those of <c>FilesFixture</c> for photos.</param>
internal sealed partial class OwnerHarness(PostgresFixture postgres, Dictionary<string, string?>? settings = null) : IAsyncDisposable
{
    public const string Panel = "/api/v1/owner";

    public MatchHarness Matches { get; } = new(postgres, settings, realFields: true);

    public Complex Complex { get; private set; } = null!;

    public Guid Field => Complex.Fields[0].Id;

    public Guid SecondField => Complex.Fields[1].Id;

    public HttpClient Owner { get; private set; } = null!;

    public HttpClient Manager { get; private set; } = null!;

    public HttpClient Scanner { get; private set; } = null!;

    public HttpClient Stranger { get; private set; } = null!;

    public HttpClient StrangeManager { get; private set; } = null!;

    public HttpClient Admin { get; private set; } = null!;

    public Guid ManagerId { get; private set; }

    public DateTimeOffset Now => Matches.Now;

    /// <summary>Noon in Baku.</summary>
    public DateTimeOffset Tomorrow => Now.AddDays(1);

    public async Task InitializeAsync()
    {
        Complex = await ComplexAsync("10:00", "02:00", ("5x5", 6000), ("7x7", 9000));
        Owner = Matches.Api.ClientFor(Complex.OwnerId, Roles.Owner);
        (Manager, ManagerId) = await StaffAsync(Owner, Complex.Id, "Manager");
        (Scanner, _) = await StaffAsync(Owner, Complex.Id, "Scanner");

        var other = await ComplexAsync("10:00", "24:00", ("5x5", 5000));
        Stranger = Matches.Api.ClientFor(other.OwnerId, Roles.Owner);
        (StrangeManager, _) = await StaffAsync(Stranger, other.Id, "Manager");
        Admin = Matches.Api.ClientFor(Guid.NewGuid(), Roles.Admin);
    }

    public ValueTask DisposeAsync() => Matches.DisposeAsync();

    public async Task<Complex> ComplexAsync(string opens, string closes, params (string Format, long Price)[] fields)
    {
        await using var scope = Matches.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FieldsDbContext>();
        var complex = Complex.Create(Guid.NewGuid(), Guid.NewGuid(), null, new ApplicationForm(
            "Test MMC", "1400000001", "Test", "Yasamal Arena", "Test küç. 1", "Yasamal", 40.4, 49.8, [], opens, closes,
            [.. fields.Select((f, i) => new FieldForm($"Meydança №{i + 1}", f.Format, "ArtificialGrass", true, 40, 20, f.Price))]), Now);
        db.Complexes.Add(complex);
        await db.SaveChangesAsync();
        return complex;
    }

    public async Task<(HttpClient Http, Guid Id)> StaffAsync(HttpClient owner, Guid complexId, string role)
    {
        var (id, phone) = await UserAsync();
        await JsonOf(await owner.PostAsJsonAsync($"{Panel}/staff", new { complexId, phone, name = "Vüqar", role }));
        return (Matches.Api.ClientFor(id, Roles.Staff), id);
    }

    /// <summary>For players whose phone is shown.</summary>
    public async Task<(Guid Id, string Phone)> UserAsync(Guid? id = null)
    {
        var (userId, phone) = (id ?? Guid.NewGuid(), TestSecrets.NewPhone());
        await Matches.ExecuteAsync(
            $"INSERT INTO identity.users (id, phone, status, created_at, session_version) VALUES ('{userId}', '{phone}', 'Active', now(), 1)");
        return (userId, phone);
    }

    // ---- calls ----

    public Task<HttpResponseMessage> GetCalendarAsync(HttpClient who, string query = "") =>
        who.GetAsync($"{Panel}/complexes/{Complex.Id}/calendar{query}");

    /// <summary>The entries of a field on a day: "12:00-13:00 Held".</summary>
    public async Task<List<JsonElement>> EntriesAsync(DateTimeOffset day, Guid? field = null)
    {
        var calendar = await JsonOf(await GetCalendarAsync(Owner, $"?date={DateOf(day)}"));
        return [.. calendar.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == (field ?? Field))
            .GetProperty("days")[0].GetProperty("entries").EnumerateArray()];
    }

    public async Task<string> StatesAsync(DateTimeOffset day, Guid? field = null) => string.Join(", ",
        (await EntriesAsync(day, field)).Select(e => $"{TimeOf(e, "startsAt")}-{TimeOf(e, "endsAt")} {TextOf(e, "state")}"));

    public static Task<JsonElement> BookingAsync(HttpClient who, Guid id) => JsonAsync(who.GetAsync($"{Panel}/bookings/{id}"));

    public static Task<HttpResponseMessage> CancelAsync(HttpClient who, Guid id, string reason = "Su borusu partlayıb") =>
        who.PostAsJsonAsync($"{Panel}/bookings/{id}/cancel", new { reason });

    public Task<HttpResponseMessage> CancelAsAdminAsync(Guid id, string reason = "Su borusu partlayıb") =>
        Admin.PostAsJsonAsync($"/api/v1/admin/bookings/{id}/cancel", new { reason });

    public static Task<HttpResponseMessage> CancelOwnAsync(HttpClient who, Guid id, string scope = "This") =>
        who.PostAsJsonAsync($"{Panel}/own-bookings/{id}/cancel", new { scope });

    public Task<HttpResponseMessage> PostOwnAsync(
        HttpClient who, DateTimeOffset start, int weeks = 1, DateTimeOffset[]? skip = null, Guid? requestId = null, Guid? field = null,
        int minutes = 60, string name = "Rauf Həsənov", string? phone = "+994500001234", long price = 5500, string? note = "Ofis komandası") =>
        who.PostAsJsonAsync($"{Panel}/own-bookings", new
        {
            requestId = requestId ?? Guid.NewGuid(), fieldId = field ?? Field, startsAt = start, minutes, weeks,
            customerName = name, customerPhone = phone, priceMinor = price, note, skip = skip ?? [],
        });

    /// <summary>The ids of the dates.</summary>
    public async Task<List<Guid>> OwnAsync(DateTimeOffset start, int weeks = 1, DateTimeOffset[]? skip = null, Guid? field = null) =>
        [.. (await JsonOf(await PostOwnAsync(Owner, start, weeks, skip, field: field))).GetProperty("bookings").EnumerateArray()
            .Select(b => b.GetProperty("id").GetGuid())];

    public Task<HttpResponseMessage> CheckOwnAsync(HttpClient who, DateTimeOffset start, int weeks = 1, int minutes = 60) =>
        who.PostAsJsonAsync($"{Panel}/own-bookings/check", new { fieldId = Field, startsAt = start, minutes, weeks });

    public Task<HttpResponseMessage> CheckClosingAsync(HttpClient who, DateTimeOffset from, DateTimeOffset to) =>
        who.PostAsJsonAsync($"{Panel}/closings/check", new { fieldId = Field, startsAt = from, endsAt = to });

    public Task<HttpResponseMessage> PostClosingAsync(
        HttpClient who, DateTimeOffset from, DateTimeOffset to, string bookings = "Keep", Guid[]? cancel = null, string reason = "Repair",
        string? comment = "Torun dəyişdirilməsi", Guid? requestId = null, Guid? field = null) =>
        who.PostAsJsonAsync($"{Panel}/closings", new
        {
            requestId = requestId ?? Guid.NewGuid(), fieldId = field ?? Field, startsAt = from, endsAt = to, reason, comment, bookings,
            cancelBookingIds = cancel ?? [],
        });

    public async Task<Guid> ClosedAsync(DateTimeOffset from, DateTimeOffset to, string bookings = "Keep", Guid[]? cancel = null) =>
        (await JsonOf(await PostClosingAsync(Owner, from, to, bookings, cancel))).GetProperty("id").GetGuid();

    public Task<HttpResponseMessage> UndoAsync(HttpClient who, Guid closingId) => who.DeleteAsync($"{Panel}/closings/{closingId}");

    // ---- results ----

    /// <summary>The match hears of it by an event.</summary>
    public async Task<JsonElement> CancelledMatchAsync(TestMatch match)
    {
        for (var i = 0; i < 400; i++)
        {
            var view = await ViewAsync(match.Captain, match);
            if (TextOf(view, "status") == "Cancelled")
            {
                return view;
            }

            await Task.Delay(25);
        }

        throw new ShouldAssertException("The match is not cancelled.");
    }

    public Task<string> StatusAsync(Guid bookingId) => Matches.ScalarAsync<string>(
        $"SELECT concat_ws(' ', status, cancel_reason) FROM bookings.bookings WHERE id = '{bookingId}'");

    /// <summary>The log of a booking: "BookingCancelled Owner Match".</summary>
    public Task<string> LogAsync(Guid bookingId) => Matches.ScalarAsync<string>($"""
        SELECT coalesce(string_agg(concat_ws(' ', action, role, target), ', ' ORDER BY at, action DESC), '')
        FROM bookings.actions WHERE booking_id = '{bookingId}'
        """);

    public Task<long> CountAsync(string fromWhere) => Matches.ScalarAsync<long>($"SELECT count(*) FROM {fromWhere}");

    public static string DateOf(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(4)).ToString("yyyy-MM-dd");

    public static string TimeOf(JsonElement json, string property) =>
        json.GetProperty(property).GetDateTimeOffset().ToOffset(TimeSpan.FromHours(4)).ToString("HH:mm");

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> response) => await JsonOf(await response);
}
