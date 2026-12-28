# Test templates

Stack: xUnit, Shouldly, Testcontainers (PostgreSQL with PostGIS, SeaweedFS for files). No in-memory database: transactions, locks
and constraints only behave correctly in real PostgreSQL.

Feature types are `internal`: a module opens them with `<InternalsVisibleTo Include="{Module}.UnitTests" />` and
`<InternalsVisibleTo Include="IntegrationTests" />` in its csproj.

## Domain unit tests (`tests/{Module}.UnitTests/`)

Pure rules without a database: `BookingHoldTests`, `LobbyTests`, `ResultSheetTests`. One test per rule, the failure paths and the happy path.

```csharp
[Fact]
public void A_side_should_have_one_score()
{
    var sheet = Entered(2);
    sheet.SendScore(_a[0], new Score(5, 3), End);

    sheet.SendScore(_a[0], new Score(6, 3), End.AddHours(1)).Error.ShouldBe(MatchesErrors.ScoreAlreadySent);
}
```

## Integration tests (`tests/IntegrationTests/{Module}/`)

Over real HTTP. What exists:

- `[Collection(PostgresCollection.Name)]` + `PostgresFixture`: one database for all tests, so a test makes its own users and rows and
  never counts the rows of others.
- `ApiFactory(postgres, settings, realAuth, clock, realFields)`: the real Api. `ClientFor(userId, Roles.Player)` signs in without an SMS;
  `realAuth: true` for tests of sessions. `Fields` is a fake unless `realFields`.
- `FakeTimeProvider` for deadlines. A timer is run by hand: `SendAsync(new MatchesModule.ResultFinal(matchId))`.
- Harnesses with ready steps: `MatchHarness`, `AccessHarness`, `ResultHarness` (`PlayedAsync`, `AgreeAsync`, `FinalizeAsync`),
  `HoldSlotHarness` (Bookings without the rest).
- `FilesFixture` (`IClassFixture`) and `files.Settings` for anything that stores a file.
- `TestSecrets` for keys and fake `+99450000xxxx` numbers.
- A published event is seen by a test subscriber (`ResultEventsHandler`, `SeatEventsHandler`), which waits instead of sleeping.

```csharp
[Collection(PostgresCollection.Name)]
public sealed class DisputeTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private readonly ResultHarness _harness = new(postgres, files.Settings);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Two_admins_at_once_should_give_one_decision()
    {
        var (match, id) = await DisputedAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => DecideAsync(NewAdmin(), id, "ScoreA"))));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(7);
    }
}
```

In a race the host must be running before the parallel part: `ApiFactory` starts it on the first client, and 20 threads would
start 20 hosts. With a fake clock, move it between steps whose order matters: equal times have no order.

## Which tests are required

| Feature kind | Domain | Validator | Integration | Retry + mismatch | Parallel |
|---|---|---|---|---|---|
| Plain command | ✔ | ✔ | ✔ | — | — |
| Booking / check-in / joining | ✔ | ✔ | ✔ | ✔ | ✔ |
| Something that happens once (decision, answer, timer) | ✔ | ✔ | ✔ | same again changes nothing | ✔ |
| Query | — | — | ✔ | — | — |
| Consumer of an integration event | — | — | ✔ (incl. duplicate delivery) | — | — |
