---
name: add-feature
description: Scaffold an Oyna use case inside a module — one feature file with command or query, validator, handler and endpoint, plus domain errors, integration events and tests. Use when the user asks to add a feature, use case, endpoint, command or query to an Oyna module.
argument-hint: <module and use case, e.g. "Bookings: hold a slot for 10 minutes" or "Teams: get team leaderboard">
---

# Add a Feature

## Workflow

1. **Find the owning module.** The module that owns the data being changed or read (see `CLAUDE.md`).
   If the use case changes data of two modules, it belongs to one of them; the other reacts to an integration event.

2. **Classify.** State change → command. Read → query. Name: verb + noun (`HoldSlot`, `GetFieldSchedule`).

3. **Classify the risk.** Answer these before writing code — they decide the template:
   - **Creates a booking, a match, a seat or a check-in?** → idempotent with `RequestId` (rule 6). Other commands that may be
     repeated are safe by their business key (one score per side, one dispute about a player).
   - **Can two users race for the same thing?** (a slot, the last place in a match, one QR ticket) →
     a database constraint guards it (exclusion / unique / CHECK) and a concurrency integration test proves it.
   - **Does it change a match or a team?** → through the store of the module, under the lock of its row: `MatchStore.ChangeAsync`,
     `ResultStore.ChangeAsync` (score and disputes), `RosterStore.ChangeAsync`. The rules are in `Lobby`, `ResultSheet`, ...
   - **Does another module care?** → publish a `*V1` integration event through `IDbContextOutbox<TDbContext>`.
   - **Is there a deadline?** → a scheduled message whose handler checks the state again (rule 8).
   - **Who may do it?** → `RequireAuthorization()`, a policy from `Common.Identity.Policies`, ownership filter by `IUserContext`.
   - **Does an admin or an owner do it?** → a line in the append-only log of the module, in the same transaction.

4. **Contract first.** Add the endpoint to `docs/api/*.yaml` before the code: the frontend works from it.
   Then the domain: invariants in the entity (`Booking.Hold(...)` returns `Result<Booking>`), errors in `{Module}Errors`.
   There are no domain events.

5. **Write the feature file** `src/Modules/{Module}/Features/{UseCase}.cs`.
   Templates: [references/command.md](references/command.md), [references/query.md](references/query.md).

6. **Migration** if the schema changed (constraints included). See `CLAUDE.md`.

7. **Tests.** Templates: [references/tests.md](references/tests.md).
   - Domain unit tests for every failure path and the happy path.
   - Validator rules, in unit tests or over HTTP.
   - Integration tests over HTTP against real PostgreSQL. For risky features (step 3) also:
     idempotent retry, payload mismatch → 409, and a parallel-requests test.

8. **Verify:** `dotnet build Oyna.slnx` then `dotnet test Oyna.slnx`. ArchitectureTests must pass.

## Conventions

- One file per use case; nested types: `Request`, `Command`/`Query`, `Validator`, `Handler`, `Endpoint`, `Response`.
  All `internal`. Never touch DI registration — scanning picks it up.
- Handlers: `internal sealed`, primary constructor, `ICommandHandler<TCommand>` / `ICommandHandler<TCommand, TResponse>` /
  `IQueryHandler<TQuery, TResponse>`. No business validation of input shape (the validator does it).
- Never `throw` for expected outcomes. Translate known database violations (exclusion `23P01`, unique `23505`)
  into domain errors with the `DbUpdateException` helpers from `Common`.
- Reads: `AsNoTracking()`, project with `.Select(...)` to a response record, never return entities.
  Feeds use keyset pagination (`Common.Data.Cursor`); `PagedList<T>` with offset only for small admin tables.
- Endpoints contain no business logic: map request → command, call handler, `result.Match(...)`.
- Always pass `CancellationToken`; use `TimeProvider`, never `DateTime.UtcNow`.

## Naming

| Artifact | Pattern | Example |
|---|---|---|
| Feature file | `{Verb}{Noun}.cs` | `HoldSlot.cs` |
| Error code | `{Module}.{Reason}` | `Bookings.SlotTaken` |
| Integration event | `{Noun}{PastVerb}V{n}` in `*.Contracts` | `SlotHeldV1` |
| Timer | public record in `{Module}Module`, handler in `src/Api/Messaging` | `BookingsModule.HoldExpired` |
| Test method | a sentence with `should` | `Two_admins_at_once_should_give_one_decision` |
