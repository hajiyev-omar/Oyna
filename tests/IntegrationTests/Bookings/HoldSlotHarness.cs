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

    public Task<FieldSlotQuote> GetSlotQuoteAsync(Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(new FieldSlotQuote(Status, OwnerId, PriceMinor));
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
