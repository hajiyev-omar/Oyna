---
name: oyna-review
description: Review pending Oyna changes against the project's conventions — module boundaries, data ownership, idempotency and concurrency of booking/joining/check-in/auth flows, error handling, security and tests. Use when the user asks to review changes, check conventions, or audit a feature before committing.
argument-hint: [optional: files, module or feature to review; defaults to the working-tree diff]
---

# Oyna Convention Review

Review the scope (default: `git diff` plus untracked files) against `CLAUDE.md`. Report findings with
`file:line`, ordered by severity. Do not fix anything unless asked.

## Checklist

### Module boundaries (blockers)
- A module `.csproj` references only `SharedKernel`, `Common` and `*.Contracts` projects.
- No new `public` types in a module assembly besides `{Module}Module`.
- `*.Contracts` contains only records (no entities, DbContexts, handlers, framework references).
- A changed contract was not edited in place — breaking changes get a new `V{n+1}` record.

### Data ownership (blockers)
- A DbContext maps only tables of its own schema. No cross-schema foreign key, join or raw SQL into another schema.
- No navigation property to another module's entity; references are Ids.
- Reads from another module go through its read-only facade (`I{Module}Queries` in `*.Contracts`); a local read model only on hot paths that filter or join. Commands across modules are events only.

### Bookings, joining, check-ins, auth (blockers)
- A command that creates a booking, a match, a seat or a check-in carries a client `RequestId`, persisted under a unique constraint in the same transaction as the change.
  Same payload → original result; different payload → `409`.
- A race-sensitive invariant (overlapping slots, last place in a match, one entry per player, one decision per dispute) is guarded by a
  database constraint, a lock taken before the check, or a single conditional `UPDATE ... WHERE ...`, not only by an earlier `SELECT`.
- Locks are taken in one order: player, field, row of the match. Several players: by id.
- A change of a match, its result or a team runs in `MatchStore`, `ResultStore` or `RosterStore`.
- Known constraint violations (`23P01`, `23505`, `23514`) are translated to domain errors, not left as 500s.
- An integration event is published through `IDbContextOutbox<T>` inside the transaction, with `FlushOutgoingMessagesAsync` after
  the commit, not sent with a plain bus. It carries `EventId`, `OccurredAt` and `Version`.
- A consumer is idempotent through a business key in the database (unique key or conditional `UPDATE ... WHERE status`), not through the Wolverine inbox: a duplicate or a replay from the dead-letter queue changes nothing.
- Prices are `long` qəpik and information only (no online payment). Timers are scheduled messages whose handler re-checks state. Core-flow changes match `docs/core-booking.md`; auth changes match `docs/api/auth.yaml`.
- Auth: SMS codes and refresh tokens are stored only as hashes; attempt limits hold under parallel requests; no secret or real phone number is committed.
- QR check-in: the TOTP code is verified server-side (time step, ticket status, the seat asked from Matches); scanning lets nobody in,
  only the confirmation does, and a second confirmed entry is a repeat.
- Rating: only new lines in `players.rating_changes`, one per player and match. What a new player ("Yeni") got is never shown,
  also not through a sum or a difference.

### Error handling
- Expected failures return `Result` with an error from `{Module}Errors`; no `throw` for business rules,
  no `try/catch` around business logic (only around the commit for known DB violations).
- Error codes are `{Module}.{Reason}` with the right `ErrorType` (NotFound 404, Conflict 409, Forbidden 403, Problem 400).
- Endpoints translate failures only via `result.Match(..., CustomResults.Problem)` and contain no business logic.

### Security
- Every new endpoint has `.RequireAuthorization()`; admin, owner, staff and HR endpoints name a policy from `Common.Identity.Policies`.
- Handlers on user-owned data filter by `IUserContext.UserId` (or the owner's field/company id); no IDOR via route ids.
- No secrets, connection strings or tokens in code or appsettings committed to git.
- Personal data (phones, photos, statements of a dispute) is not written to logs.
- A file leaves the storage only through an endpoint that checks the rights; its type is read from the content.

### Correctness details
- `CancellationToken` is accepted and passed through on every async path.
- `TimeProvider` is used; no `DateTime.Now/UtcNow` in module code.
- Reads use `AsNoTracking()` and project with `.Select(...)`; lists have a stable `OrderBy`: keyset pagination for feeds, offset only for small admin tables.
- No N+1: no queries inside loops over query results.

### Database & migrations
- Schema changes have a migration in the owning module, with constraints added in the migration.
- The migration is additive or has a safe two-step plan for renames and drops.

### Tests
- Domain tests cover every failure path and the happy path.
- Validator rules are tested, in unit tests or over HTTP.
- `docs/api/*.yaml` says what the endpoint does, with its error codes.
- New endpoints have integration tests over HTTP on real PostgreSQL.
- Booking/joining/check-in features have: idempotent retry, payload mismatch → 409, and a parallel-requests test.
- Consumers have a duplicate-delivery test.
- `ArchitectureTests` still pass.

## Output format

Group findings into **Blockers**, **Convention violations** and **Test gaps**. For each finding give `file:line`,
the problem, and a one-line fix. End with a verdict: *ready to commit*, or what must change first.
If nothing is found, say so and run `dotnet build Oyna.slnx` and `dotnet test Oyna.slnx` to confirm.
