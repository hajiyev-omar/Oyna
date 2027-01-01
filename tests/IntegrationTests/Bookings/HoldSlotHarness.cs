using System.Collections.Concurrent;
using Access;
using Api.Messaging;
using Bookings;
using Bookings.Features;
using Championships.Contracts;
using Common.Messaging;
using Fields.Contracts;
using Matches;
using Matches.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Settings.Contracts;
using SharedKernel;
using Wolverine;

namespace IntegrationTests.Bookings;

/// <summary>Stands in for the Fields module. Counts calls to prove when it is (not) asked.</summary>
internal sealed class FakeFieldsQueries : IFieldsQueries
{
    private int _calls;

    public Guid OwnerId { get; } = Guid.NewGuid();

    public long PriceMinor { get; set; } = 6000;

    public SlotQuoteStatus Status { get; set; } = SlotQuoteStatus.Available;

    public string Format { get; set; } = "5x5";

    public double Latitude { get; set; } = 40.38;

    public double Longitude { get; set; } = 49.84;

    public int Calls => _calls;

    /// <summary>When set, the call throws: the way to test what an unexpected failure looks like to a client.</summary>
    public Exception? Failure { get; set; }

    private TaskCompletionSource _everyoneArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _expected;
    private int _arrived;

    /// <summary>
    /// Makes the next <paramref name="callers"/> quote requests wait for each other. All of them are then inside the
    /// handler at the same moment and reach the database together: a real race, not a lucky interleaving.
    /// A caller that never gets company fails after 15 s, which shows the requests were serialised somewhere.
    /// </summary>
    public void RequireConcurrency(int callers)
    {
        _everyoneArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _arrived = 0;
        _expected = callers;
    }

    public async Task<FieldSlotQuote> GetSlotQuoteAsync(Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        if (Failure is not null)
        {
            throw Failure;
        }

        if (_expected > 0)
        {
            if (Interlocked.Increment(ref _arrived) == _expected)
            {
                _everyoneArrived.TrySetResult();
            }

            await _everyoneArrived.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }

        return new FieldSlotQuote(Status, OwnerId, PriceMinor);
    }

    /// <summary>Fields with names of their own.</summary>
    public ConcurrentDictionary<Guid, FieldCard> Cards { get; } = new();

    public Task<FieldCard?> GetFieldCardAsync(Guid fieldId, CancellationToken cancellationToken) =>
        Task.FromResult<FieldCard?>(Cards.GetValueOrDefault(fieldId) ?? new FieldCard(
            ComplexOf(fieldId).Id, "Meydança №1", "Test Arena", "Test küç. 1", "Yasamal", Latitude, Longitude, Format, Indoor: true));

    /// <summary>Every field belongs to it, unless a test says otherwise.</summary>
    public ComplexCard Complex { get; } = new(Guid.NewGuid(), "Test Arena", "Test küç. 1", []);

    /// <summary>More complexes with their fields, by owner. The one above belongs to nobody.</summary>
    public ConcurrentDictionary<Guid, List<ComplexCard>> Owned { get; } = new();

    private ComplexCard ComplexOf(Guid fieldId) =>
        Owned.Values.SelectMany(c => c).FirstOrDefault(c => c.Fields.Any(f => f.Id == fieldId)) ?? Complex;

    public Task<IReadOnlyList<ComplexCard>> GetComplexesOfOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ComplexCard>>([.. Owned.GetValueOrDefault(ownerId, [])]);

    public Task<IReadOnlyList<ComplexCard>> GetComplexesAsync(
        IReadOnlyCollection<Guid> complexIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ComplexCard>>(
            [.. Owned.Values.SelectMany(c => c).Append(Complex).Where(c => complexIds.Contains(c.Id))]);

    /// <summary>Complexes an admin has hidden.</summary>
    public ConcurrentDictionary<Guid, bool> Hidden { get; } = new();

    public Task<IReadOnlyList<ComplexCard>> GetVisibleComplexesAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ComplexCard>>(
            [.. Owned.Values.SelectMany(c => c).Append(Complex).Where(c => !Hidden.ContainsKey(c.Id)).OrderBy(c => c.Name)]);

    /// <summary>The answer about full hours. The real one is tested with Fields.</summary>
    public Func<IReadOnlyCollection<Guid>, string, DateOnly, DateOnly, ComplexLoad>? Load { get; set; }

    public Task<ComplexLoad> GetLoadAsync(
        IReadOnlyCollection<Guid> complexIds, string format, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult((Load ?? throw new NotSupportedException())(complexIds, format, from, to));

    public Task<ComplexSchedule?> GetScheduleAsync(
        Guid complexId, DateOnly from, DateOnly to, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<DateOnly> GetWorkingDayAsync(Guid complexId, DateTimeOffset at, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<WeeklySlots?> GetWeeklySlotsAsync(
        Guid fieldId, DateTimeOffset startsAt, int minutes, int weeks, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<FieldStats> GetStatsAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Stands in for the Settings module: the defaults until a test changes them.</summary>
internal sealed class FakeSettingsQueries : ISettingsQueries
{
    public PlatformSettings Current { get; set; } = new(24, 2, 10, 60, 30, 24, 72, 3);

    public Task<PlatformSettings> GetCurrentAsync(CancellationToken cancellationToken) => Task.FromResult(Current);
}

/// <summary>Stands in for the Matches module: nobody plays and no booking has a match until a test says so.</summary>
internal sealed class FakeMatchesQueries : IMatchesQueries
{
    private readonly ConcurrentQueue<(Guid PlayerId, ActiveMatch Match)> _active = new();

    /// <summary>Bookings with a match.</summary>
    public ConcurrentDictionary<Guid, bool> Bookings { get; } = new();

    public void Add(Guid playerId, Guid bookingId, DateTimeOffset startsAt)
    {
        Bookings[bookingId] = true;
        _active.Enqueue((playerId, new ActiveMatch(
            Guid.NewGuid(), bookingId, startsAt, startsAt.AddHours(1), "Arena", "1", IsCaptain: true)));
    }

    public Task<IReadOnlyList<ActiveMatch>> GetActiveMatchesAsync(Guid playerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ActiveMatch>>([.. _active.Where(a => a.PlayerId == playerId).Select(a => a.Match)]);

    public Task<IReadOnlySet<Guid>> FindBookingsWithMatchAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(bookingIds.Where(Bookings.ContainsKey).ToHashSet());

    public Task<MatchRoster?> GetRosterAsync(Guid matchId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<MatchRoster?> GetRosterOfBookingAsync(Guid bookingId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<MatchRoster>> FindRostersAsync(
        IReadOnlyCollection<Guid> fieldIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<Guid, BookedMatch>> GetOfBookingsAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyDictionary<Guid, int>> CountFinishedAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<PlayerHistory> GetHistoryAsync(Guid playerId, DateTimeOffset since, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<int> CountOpenDisputesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Stands in for the Championships module: there are no games.</summary>
internal sealed class NoChampionships : IChampionshipsQueries
{
    public Task<IReadOnlyDictionary<Guid, GameCard>> GetGamesAsync(
        IReadOnlyCollection<Guid> gameIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, GameCard>>(new Dictionary<Guid, GameCard>());
}

/// <summary>
/// The real handler pipeline (validation and logging decorators included) over real PostgreSQL, with a fake clock and a
/// fake Fields, Settings and Matches, inside a started Wolverine host configured exactly like Api. The test assembly's
/// <see cref="BookingEventsHandler"/> subscribes to the events, so they are stored and delivered as they are to a
/// real consumer.
/// </summary>
internal sealed class HoldSlotHarness : IAsyncDisposable
{
    private readonly IHost _host;

    public HoldSlotHarness(PostgresFixture postgres, Dictionary<string, string?>? settings = null)
    {
        Clock = new FakeTimeProvider(new DateTimeOffset(2030, 6, 1, 12, 0, 0, TimeSpan.Zero));

        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>(TestSecrets.Settings) { ["ConnectionStrings:Database"] = postgres.ConnectionString });
        builder.Configuration.AddInMemoryCollection(settings ?? []);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton<IFieldsQueries>(Fields)
            .AddSingleton<ISettingsQueries>(Settings)
            .AddBookings(builder.Configuration)
            .AddAccess(builder.Configuration)   // Matches asks it who has entered
            .AddMatches(builder.Configuration)   // Api's handlers of booking events belong to it
            .AddSingleton<IMatchesQueries>(Matches)
            .AddSingleton<IChampionshipsQueries>(new NoChampionships())
            .AddHandlerDecorators();
        builder.UseWolverine(options =>
        {
            Messaging.Configure(options, postgres.ConnectionString);
            options.Discovery.IncludeAssembly(typeof(BookingEventsHandler).Assembly);
        });

        _host = builder.Build();
        postgres.ResetMessaging();
        _host.Start();
    }

    public FakeTimeProvider Clock { get; }

    public FakeFieldsQueries Fields { get; } = new();

    public FakeSettingsQueries Settings { get; } = new();

    public FakeMatchesQueries Matches { get; } = new();

    public IServiceProvider Services => _host.Services;

    public DateTimeOffset Now => Clock.GetUtcNow();

    /// <summary>A slot start that is comfortably in the future: now + 2 days.</summary>
    public DateTimeOffset Start => Now.AddDays(2);

    public async Task<Result<HoldSlot.Response>> HoldAsync(
        Guid userId, Guid requestId, Guid fieldId, DateTimeOffset startsAt, DateTimeOffset? endsAt = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<HoldSlot.Command, HoldSlot.Response>>();

        return await handler.Handle(
            new HoldSlot.Command(userId, requestId, fieldId, startsAt, endsAt ?? startsAt.AddHours(1)),
            CancellationToken.None);
    }

    /// <summary>Delivers the timer message now, through Wolverine and Api's handler, as the scheduler would.</summary>
    public Task FireHoldExpiredAsync(Guid bookingId) =>
        Services.GetRequiredService<IMessageBus>().InvokeAsync(new BookingsModule.HoldExpired(bookingId));

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
        TestPools.Release();
    }
}
