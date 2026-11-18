# Oyna — notes for Claude Code

Oyna is a football-field booking and player-matching platform (diploma project, one developer).
Backend: .NET 10 modular monolith. Clients: React Native (players, field staff scanner), React (field owners, company HR, admins).
Match these conventions so generated code looks hand-written.

**The core flow (slot → group payment → match → entry) is specified in `docs/core-booking-payments.md`:**
state machines, sequence diagrams, ledger postings, integration events and DDL. Read it before touching
Bookings, Matches, Payments or Access. If code and that document disagree, stop and ask.

## Architecture

Modular monolith. One process, one PostgreSQL database (with `btree_gist` and `postgis`), **one schema per module**.
The one exception is the infrastructure schema `wolverine` (outbox, inbox, scheduled messages) owned by Api and created by `--migrate`.

```
src/
  Api/                         Composition root: Program.cs, auth, OpenAPI, rate limiting, health,
                               OpenTelemetry, --migrate entry point, bootstrap migration for extensions
  SharedKernel/                Result, Error, ErrorType, Entity, IDomainEvent, Money helpers (Split). No dependencies.
  Common/                      ICommand/IQuery + handlers, Validation/Logging decorators, IEndpoint,
                               CustomResults, IUserContext, DbUpdateException helpers, idempotent-request store
  Modules/
    {Module}/                  One assembly. Domain/, Features/, Data/, Consumers/, Facade/, {Module}Module.cs
    {Module}.Contracts/        Versioned integration events (records) and read-only facade interfaces + DTOs.
                               References System.* only.
tests/
  ArchitectureTests/           Module boundary rules (see below). No Docker needed.
  IntegrationTests/            Real PostgreSQL via Testcontainers. Concurrency tests live here.
  {Module}.UnitTests/          Pure domain logic, validators, property tests (Split, ledger balance).
docs/
  core-booking-payments.md     Core flow specification (source of truth for the four core modules).
```

### Modules

| Module | Owns | Schema | Depth |
|---|---|---|---|
| Fields | Complexes, fields, opening hours, price grid, geo location (PostGIS) | `fields` | core |
| Bookings | Slots and **the booking process and all its timers**: hold, collection deadline, completion, owner blocks | `bookings` | core |
| Matches | Matches, seats, captains, join requests, team split, score | `matches` | core |
| Payments | Collections, payables, payments, refunds, **double-entry ledger**, corporate balances, employee limits, payouts | `payments` | core |
| Players | Profile, Elo rating log, reputation, SİMA status | `players` | thin |
| Access | Signed QR tickets, check-ins (scan → staff confirm), manual entry | `access` | thin |
| Companies | Legal entities, HR users, corporate teams, employee limits (source) | `companies` | thin |
| Notifications | Push, SMS, SignalR; delivery records are the source of truth, unique `(event_id, channel, recipient)`; clients re-read state after reconnect | `notifications` | thin |
| Teams | Teams, rosters, team rating, challenges | `teams` | thin |
| Championships | Championships, applications, groups, brackets | `championships` | light |
| Community | Forum | `community` | light |

*core* = full depth, concurrency tests first. *thin* = real rules, few features. *light* = simple CRUD with the
same conventions; required in scope (the supervisor asked for them), but no extra machinery.
A module is a business area, not a table. Add new modules with `/add-module`.

## Golden rules (violations are blockers)

1. **Module boundaries.** A module references only `SharedKernel`, `Common` and other modules' `*.Contracts`.
   The only `public` type in a module assembly is `{Module}Module` (plus generated EF migrations). Facade
   implementations are `internal` and registered by it. Everything else is `internal`.
2. **Data ownership.** A module reads and writes only its own schema. No cross-schema foreign keys,
   no joins into another schema, no navigation properties to another module's entities — reference by Id.
3. **Commands between modules = integration events only**, published through **Wolverine's EF Core
   transactional outbox** (`IDbContextOutbox<TDbContext>`). Never call another module's handlers or DbContext.
   **Reads between modules** go through a read-only facade (`I{Module}Queries` in `*.Contracts`, `internal`
   implementation). Keep a **local read model** only where a hot path needs filtering or joins
   (open-match search by rating and distance, ticket validation, the booking copy in Matches for display).
   **Decisions about money never read a copy:** refund guards read the source through its facade. Transport: Wolverine **durable local queues**
   by default; RabbitMQ is a configuration switch, not a requirement.
4. **Contracts are versioned snapshots:** `SlotHeldV1`. Adding a nullable field is allowed in place;
   a breaking change means a new `V2` record. Every event carries `EventId`, `OccurredAt` and the aggregate `Version`.
5. **Errors, not exceptions.** Expected failures return `Result`/`Result<T>` with an `Error` from
   `{Module}Errors`. Codes: `"{Module}.{Reason}"`, e.g. `Bookings.SlotTaken`.
   `Result<T>` has implicit conversions from both `T` and `Error`, so handlers write `return value;` or `return SomeErrors.X;`.
6. **Idempotency by business keys, not by the inbox.** Commands that create a booking, a seat, a payment or a
   check-in carry a client-generated `RequestId`, stored as `(user_id, request_id)` with a payload hash in the
   **same transaction** as the change. Same payload → original result (200). Different payload → 409.
   Consumers are idempotent through unique keys in the database (`payables.id = SeatId`, `refund_key`,
   `ledger_transactions.idempotency_key`, `tickets.seat_id`, `rating_changes (player_id, match_id)`) and
   conditional `UPDATE ... WHERE status = <expected>` (0 rows = already done). The Wolverine inbox only
   filters short-term duplicates of the same message.
7. **The database enforces invariants** that concurrency can break: exclusion constraint against overlapping
   slots (filtered by active statuses), CHECK on collected ≤ target, balances, employee limits and seat numbers,
   unique keys for idempotency. Code checks give nice errors; constraints give guarantees.
8. **Timers are durable scheduled messages; state is the truth.** Every deadline (hold, seat payment,
   collection deadline, booking end, score timeout) is a Wolverine scheduled message. The handler re-checks
   the state with a conditional update and does nothing if the transition already happened. Timers fire
   60 s after the deadline the user sees. A payment is accepted only if its payable is `Open` and not expired
   **at capture time**; otherwise it is `CapturedLate` and refunded automatically.
9. **Money.** Amounts are `long` in qəpik (`bigint` in the DB), never `decimal` in storage. Payments keeps an
   append-only **double-entry ledger**; every transaction balances to zero. A refund references the original
   payment and returns no more than was taken, by the same method (per seat for `TopUp` and `Bundle`). Shares use `Money.Split(total, n)`
   (remainder goes to the lowest seat numbers, the captain first). Commission is computed once at settlement:
   `owner = price − commission`. Payment providers sit behind `IPaymentGateway`; the diploma uses a realistic
   fake (intent → provider call with idempotency key → signed webhook, `Unknown` on timeout, reconciliation job).
10. **Time.** Use `TimeProvider` (never `DateTime.UtcNow`). Slots are `tstzrange` `[)` in `timestamptz`;
    each field has an IANA time zone (`Asia/Baku`), opening hours and prices are local time.
    Clients get `expiresAt` plus server time and count down from those.
11. **`CancellationToken` everywhere**, `AsNoTracking` + `.Select(...)` projection for reads, keyset pagination
    for feeds (forum, open matches), `PagedList<T>` with offset only for small admin tables.

## Inside a module

```
Modules/Bookings/
  BookingsModule.cs            public static: AddBookings(...), MapBookings(...)
  Domain/                      Booking.cs, BookingErrors.cs, BookingStatus.cs, BookingHeldDomainEvent.cs
  Features/                    HoldSlot.cs, CancelBooking.cs, GetFieldSchedule.cs — one file per use case
  Data/                        BookingsDbContext.cs, Configurations/, Migrations/
  Consumers/                   Handlers for other modules' integration events
  Timers/                      Scheduled-message handlers (HoldExpired, CollectionDeadline, ...)
  Facade/                      Internal implementation of IBookingsQueries
```

A feature file is a static class holding `Command`/`Query`, `Validator`, `Handler`, `Endpoint` and DTOs.
Handlers use our own `ICommandHandler`/`IQueryHandler` (no MediatR, no Wolverine for in-module calls),
are `internal sealed` with primary constructors, discovered by Scrutor (`publicOnly: false`) and wrapped by
`ValidationDecorator` + `LoggingDecorator`. Use `/add-feature`.

Status columns are stored as strings (`HasConversion<string>()`), partial indexes via `HasFilter`, `EXCLUDE`
constraints and triggers via `migrationBuilder.Sql`. Rows with a status use `xmin` as a concurrency token.

## API

- All routes under `/api/v1`. Clients localise errors by the stable `code`; the server translates only
  push and SMS (language from the profile).
- Errors → HTTP: `Validation`/`Problem` → 400 · `Forbidden` → 403 · `NotFound` → 404 · `Conflict` → 409 · `Failure` → 500.
  Endpoints translate only via `result.Match(..., CustomResults.Problem)`.
  Create → 201, idempotent replay → 200, void command → 204, eventually consistent action → 202.
  A client that is ahead of an event gets 409 `{Module}.NotReady` and retries (max 3, 300 ms).
- Rate limiting (built-in ASP.NET Core limiter, per user): slot holds, joining matches, SMS, forum posts.
  At most one `Held` and at most two `Held` + `Collecting` bookings per player (unique index + advisory lock in `HoldSlot`).

## Auth and identity

Keycloak issues JWTs. Roles: `player`, `field_owner`, `field_staff`, `company_hr`, `admin`.
Endpoints call `.RequireAuthorization()` and, when needed, `.HasPermission("bookings:manage")`.
Handlers on user-owned data filter by `IUserContext.UserId` (or the owner's field/company id).
The player profile is created on the first authenticated request. From SİMA store only the status, the date
and, if needed, a hash of the identifier. Deleting an account anonymises the profile; financial records stay by id.

## QR tickets and entry

Ticket payload is signed (HMAC with key rotation) and carries ticket id, match id and validity window.
Scanning creates a `Scanned` check-in; entry counts only when staff **confirms** the person. Manual entry is
allowed only for a player with a paid seat (or a seat the captain covered and assigned) and needs a reason.
A unique index allows one confirmed entry per player per booking. Refunds and leaving revoke the ticket.

## Caching

`HybridCache` (Redis as L2) with a short TTL (30–60 s) as a safety net. Keys come from `{Module}CacheKeys`.
Every command that changes cached data removes the key **after** a successful commit, and consumers of other
modules' events invalidate too (a price change in Fields clears the schedule). **Commands never read the cache**;
the price is copied into the booking at hold time. Hot reads: field schedule, leaderboards, championship bracket.

## Observability and audit

OpenTelemetry traces across the outbox (one trace per saga), correlation id and `RequestId` in logs.
Metrics: outbox backlog, dead letters, bookings stuck in an intermediate status past their deadline.
Retries with backoff, a dead-letter queue with an alert, and manual replay (safe because of rule 6).
Admin, owner and HR actions write an append-only audit log in the same transaction.

## Tests that must exist (core modules)

- N parallel holds on one slot → exactly one succeeds.
- Race for the last seat of a match.
- Repeat with the same `RequestId` → same result; different payload → 409.
- Deadline vs. payment with `FakeTimeProvider` (late payment is refunded, slot is not resurrected).
- Property tests: `Money.Split` sums to the total; every ledger transaction balances.
- Snapshot tests of contracts (rule 4 checked automatically).

## Build, test, migrate

- `dotnet build Oyna.slnx` — `TreatWarningsAsErrors` is on; keep it warning-clean.
- `dotnet test Oyna.slnx` — Docker must be running (Testcontainers).
- `dotnet test --filter "FullyQualifiedName~ArchitectureTests"` — fast boundary check.
- Migration for one module:
  `dotnet ef migrations add {Name} --project src/Modules/{Module} --startup-project src/Api --context {Module}DbContext --output-dir Data/Migrations`
- Each module has its own `__EFMigrationsHistory` table in its schema. Extensions (`btree_gist`, `postgis`)
  come from a bootstrap migration in Api. Apply with `dotnet run --project src/Api -- --migrate`
  (a separate step, never on app start in production).

## Skills

`/add-module` (new business area) · `/add-feature` (use case) · `/oyna-review` (convention review before commit).
