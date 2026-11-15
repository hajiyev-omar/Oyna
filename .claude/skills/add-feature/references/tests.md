# Test templates

Stack: xUnit, Shouldly, Testcontainers (PostgreSQL 17; RabbitMQ only if the broker switch is on). No in-memory database: transactions,
locks and constraints only behave correctly in real PostgreSQL.

## Domain unit tests (`tests/{Module}.UnitTests/`)

One test per failure path plus the happy path.

```csharp
public sealed class BookingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 7, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Hold_should_fail_when_slot_is_in_the_past()
    {
        Result<Booking> result = Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now.AddHours(-1), TimeSpan.FromHours(1), Now);

        result.Error.ShouldBe(BookingErrors.SlotInPast);
    }

    [Fact]
    public void Hold_should_keep_slot_for_ten_minutes_and_raise_event()
    {
        Booking booking = Booking.Hold(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now.AddDays(1), TimeSpan.FromHours(1), Now).Value;

        booking.HeldUntil.ShouldBe(Now.AddMinutes(10));
        booking.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<BookingHeldDomainEvent>();
    }
}
```

## Validator tests

```csharp
[Fact]
public void Validator_should_reject_empty_request_id() =>
    new HoldSlot.Validator()
        .TestValidate(new HoldSlot.Command(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(1), TimeSpan.FromHours(1)))
        .ShouldHaveValidationErrorFor(c => c.RequestId);
```

Feature types are `internal`: the module exposes them to tests with
`<InternalsVisibleTo Include="{Module}.UnitTests" />` and `<InternalsVisibleTo Include="IntegrationTests" />` in its csproj.

## Integration tests (`tests/IntegrationTests/{Module}/`)

Over real HTTP with an authenticated test client.

```csharp
[Collection(nameof(IntegrationTestCollection))]
public sealed class HoldSlotTests(IntegrationTestWebAppFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public async Task Hold_should_return_created_when_slot_is_free()
    {
        Guid fieldId = await SeedFieldAsync();

        HttpResponseMessage response = await HoldAsync(fieldId, Guid.NewGuid(), Tomorrow18);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Retry_with_same_request_id_should_create_one_booking()
    {
        Guid fieldId = await SeedFieldAsync();
        var requestId = Guid.NewGuid();

        (await HoldAsync(fieldId, requestId, Tomorrow18)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await HoldAsync(fieldId, requestId, Tomorrow18)).IsSuccessStatusCode.ShouldBeTrue();

        (await CountBookingsAsync(fieldId)).ShouldBe(1);
    }

    [Fact]
    public async Task Same_request_id_with_different_payload_should_return_conflict()
    {
        Guid fieldId = await SeedFieldAsync();
        var requestId = Guid.NewGuid();
        await HoldAsync(fieldId, requestId, Tomorrow18);

        HttpResponseMessage response = await HoldAsync(fieldId, requestId, Tomorrow18.AddHours(2));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Parallel_holds_on_same_slot_should_allow_exactly_one()
    {
        Guid fieldId = await SeedFieldAsync();

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => HoldAsync(fieldId, Guid.NewGuid(), Tomorrow18)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(19);
    }

    [Fact]
    public async Task Hold_should_publish_slot_held_event()
    {
        Guid fieldId = await SeedFieldAsync();

        (Guid bookingId, ITrackedSession session) = await TrackAsync(() => HoldAsync(fieldId, Guid.NewGuid(), Tomorrow18));

        session.Sent.SingleMessage<SlotHeldV1>().FieldId.ShouldBe(fieldId);
    }
}
```

Use Wolverine's tracked sessions (`ITrackedSession`) to assert published messages instead of sleeping.
`HoldAsync`, `SeedFieldAsync`, `CountBookingsAsync` and `TrackAsync` are small helpers in the test class or
`BaseIntegrationTest`; `TrackAsync` wraps the call in Wolverine's `TrackActivity()` and returns the session.

## Which tests are required

| Feature kind | Domain | Validator | Integration | Retry + mismatch | Parallel |
|---|---|---|---|---|---|
| Plain command | ✔ | ✔ | ✔ | — | — |
| Money / booking / check-in / joining | ✔ | ✔ | ✔ | ✔ | ✔ |
| Query | — | — | ✔ | — | — |
| Consumer of an integration event | — | — | ✔ (incl. duplicate delivery) | — | — |
