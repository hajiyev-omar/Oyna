using Bookings;
using Bookings.Features;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SharedKernel;

namespace IntegrationTests.Bookings;

/// <summary>Stands in for the Fields module, which does not exist yet. Counts calls to prove when it is (not) asked.</summary>
internal sealed class FakeFieldsQueries : IFieldsQueries
{
    private int _calls;

    public Guid OwnerId { get; } = Guid.NewGuid();

    public long PriceMinor { get; set; } = 6000;

    public SlotQuoteStatus Status { get; set; } = SlotQuoteStatus.Available;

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
}

/// <summary>The real handler pipeline (validation and logging decorators included) over real PostgreSQL, with a fake clock and a fake Fields.</summary>
internal sealed class HoldSlotHarness : IAsyncDisposable
{
    public HoldSlotHarness(PostgresFixture postgres, Dictionary<string, string?>? settings = null)
    {
        Clock = new FakeTimeProvider(new DateTimeOffset(2030, 6, 1, 12, 0, 0, TimeSpan.Zero));

        var values = new Dictionary<string, string?> { ["ConnectionStrings:Database"] = postgres.ConnectionString };
        foreach (var (key, value) in settings ?? [])
        {
            values[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        Services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton<IFieldsQueries>(Fields)
            .AddBookings(configuration)
            .AddHandlerDecorators()
            .BuildServiceProvider();
    }

    public FakeTimeProvider Clock { get; }

    public FakeFieldsQueries Fields { get; } = new();

    public ServiceProvider Services { get; }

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

    public ValueTask DisposeAsync() => Services.DisposeAsync();
}
