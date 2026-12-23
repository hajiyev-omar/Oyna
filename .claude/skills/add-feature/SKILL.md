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
   - **Creates a booking, a match, a match membership or a check-in?** → idempotent with `RequestId` (rule 6).
   - **Can two users race for the same thing?** (a slot, the last place in a match, one QR ticket) →
     a database constraint guards it (exclusion / unique / CHECK) and a concurrency integration test proves it.
   - **Does another module care?** → publish a `*V1` integration event through `IDbContextOutbox<TDbContext>`.
   - **Does it change cached data?** → remove the `{Module}CacheKeys` entry after commit.
   - **Who may do it?** → `RequireAuthorization()`, permission, ownership filter by `IUserContext`.

4. **Domain first.** Put invariants in the entity (`Booking.Hold(...)` returns `Result<Booking>`), errors in
   `{Module}Errors`, domain events as `sealed record ... : IDomainEvent`.

5. **Write the feature file** `src/Modules/{Module}/Features/{UseCase}.cs`.
   Templates: [references/command.md](references/command.md), [references/query.md](references/query.md).

6. **Migration** if the schema changed (constraints included). See `CLAUDE.md`.

7. **Tests.** Templates: [references/tests.md](references/tests.md).
   - Domain unit tests for every `Result.Failure` path and the happy path.
   - Validator tests per rule.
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
  Lists return `PagedList<T>`.
- Endpoints contain no business logic: map request → command, call handler, `result.Match(...)`.
- Always pass `CancellationToken`; use `TimeProvider`, never `DateTime.UtcNow`.

## Naming

| Artifact | Pattern | Example |
|---|---|---|
| Feature file | `{Verb}{Noun}.cs` | `HoldSlot.cs` |
| Error code | `{Module}.{Reason}` | `Bookings.SlotTaken` |
| Domain event | `{Entity}{PastVerb}DomainEvent` | `BookingHeldDomainEvent` |
| Integration event | `{Noun}{PastVerb}V{n}` in `*.Contracts` | `SlotBookedV1` |
| Test method | `{Action}_should_{outcome}_when_{condition}` | `Hold_should_return_conflict_when_slot_is_taken` |
