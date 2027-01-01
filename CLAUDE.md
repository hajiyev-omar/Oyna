# Oyna — notes for Claude Code

Oyna is a football-field booking and player-matching platform (diploma project, one developer, deadline December).
Backend: .NET 10 modular monolith. Clients: React Native (players, field staff scanner), React (field owners, company HR, admins).
Match these conventions so generated code looks hand-written. Keep explanations short.

**The core flow (slot → match → entry) is specified in `docs/core-booking.md`:** state machines, sequence
diagrams, integration events and DDL. Read it before touching Bookings, Matches or Access.
If code and that document disagree, stop and ask. The API contracts are
`docs/api/auth.yaml`, `docs/api/admin-users.yaml`, `docs/api/fields.yaml`, `docs/api/companies.yaml`,
`docs/api/settings.yaml`, `docs/api/players.yaml`, `docs/api/teams.yaml`, `docs/api/matches.yaml` (with `/bookings/holds`),
`docs/api/results.yaml` (score, disputes), `docs/api/access.yaml` (staff, tickets, scanner),
`docs/api/dashboard.yaml` (A-02), `docs/api/championships.yaml`, `docs/api/community.yaml` (the forum, A-14) and
`docs/api/owner.yaml` (the owner panel: calendar, own bookings, cancelling, closing time, prices, settings, analytics).
Clients are built on them: an existing answer only gets new fields, nothing is renamed or removed, and no enum gets a new value.

**No online payment.** The price is information only and is paid at the field. There is no Payments module,
no ledger, no refunds and no group payment.

## Architecture

Modular monolith. One process, one PostgreSQL database (with `btree_gist` and `postgis`), **one schema per module**.
The one exception is the infrastructure schema `wolverine` (outbox, inbox, scheduled messages) owned by Api and created by `--migrate`.

```
src/
  Api/                         Composition root: Program.cs, JWT validation, CORS, OpenAPI, rate limiting, health,
                               --migrate entry point, bootstrap migration for extensions.
                               Dashboard/ is the only feature here: it joins the numbers of the modules' facades
  SharedKernel/                Result, Error, ErrorType. No dependencies.
  Common/                      ICommand/IQuery + handlers, Validation/Logging decorators, IEndpoint,
                               CustomResults, IUserContext, DbUpdateException helpers, idempotent-request store,
                               IFileStorage (S3)
  Modules/
    {Module}/                  One assembly. Domain/, Features/, Data/, Consumers/, Facade/, {Module}Module.cs
    {Module}.Contracts/        Versioned integration events (records) and read-only facade interfaces + DTOs.
                               References System.* only.
tests/
  ArchitectureTests/           Module boundary rules (see below). No Docker needed.
  IntegrationTests/            Real PostgreSQL via Testcontainers. Concurrency tests live here.
  {Module}.UnitTests/          Pure domain logic, validators.
docs/
  core-booking.md              Core flow specification (source of truth for Bookings, Matches, Access).
  api/                         OpenAPI contracts shared with the frontend (auth.yaml, admin-users.yaml, fields.yaml, companies.yaml, settings.yaml, players.yaml, teams.yaml, matches.yaml, results.yaml, access.yaml, dashboard.yaml, championships.yaml, community.yaml, owner.yaml).
frontend/                      Clients. Has its own CLAUDE.md; backend rules do not apply there.
```

### Modules

| Module | Owns | Schema | Depth |
|---|---|---|---|
| Identity | Users by phone, SMS codes, roles, refresh tokens. Issues JWTs | `identity` | core |
| Fields | Complexes, fields, opening hours, price grid (information only), the logs of all of them, changes that wait for an admin, geo location (PostGIS), search and free hours: busy periods come from `IBookingsQueries`. Hours are a hint, the hold decides | `fields` | core |
| Bookings | Slots and **the booking process and its timers**: hold, booking end; the calendar of the owner, own bookings, closed time, cancelling by the owner or an admin | `bookings` | core |
| Matches | Matches, seats, captains, requests, invitations, team split, gathering deadline, the limit of active matches, the score and disputes. Every change of a match runs in `MatchStore.ChangeAsync`, under the lock of its row, and every rule about places is in `Lobby`. The result goes through `ResultStore.ChangeAsync` (the same lock), its rules are in `ResultSheet` | `matches` | core |
| Players | Profile, Elo rating log (`MatchResultConsumer` is the only writer after the start), friends. Others read names, ratings and rating changes through `IPlayersQueries` | `players` | thin |
| Access | Staff of a complex, tickets with a TOTP code, check-ins (scan → staff confirm), manual and offline entry, no-shows. Others ask `IAccessQueries` | `access` | thin |
| Companies | Legal entities, HR users, corporate teams and leagues. No money | `companies` | thin |
| Settings | Platform settings of A-16, typed, append-only versions. Others read `ISettingsQueries` once per command and store what they need | `settings` | thin |
| Notifications | Push, SMS, SignalR; delivery records are the source of truth, unique `(event_id, channel, recipient)`; clients re-read state after reconnect | `notifications` | thin |
| Teams | Teams, rosters (at most 16), team rating log, challenges (later). Every change of a team runs in `RosterStore.ChangeAsync`, under the lock of its row | `teams` | thin |
| Championships | Championships with their timers, applications with squads, groups, games with their hours, results, goals and the bracket. Every change runs in `ChampionshipStore.ChangeAsync`, or `GameStore.ChangeAsync` for games, under the lock of its row; the rules of games are in `Tournament` | `championships` | thin |
| Community | The forum: topics, replies, likes, complaints, writing bans. What a player writes runs in `ForumStore.WriteAsync` under their lock, what an admin decides in `ForumStore.ModerateAsync` under the lock of the author and the message | `community` | light |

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
   (open-match search by distance: the match copies its field at creation; ticket validation).
   Transport: Wolverine **durable local queues** by default; RabbitMQ is a configuration switch, not a requirement.
4. **Contracts are versioned snapshots:** `SlotHeldV1`. Adding a nullable field is allowed in place;
   a breaking change means a new `V2` record. Every event carries `EventId`, `OccurredAt` and the aggregate `Version`.
5. **Errors, not exceptions.** Expected failures return `Result`/`Result<T>` with an `Error` from
   `{Module}Errors`. Codes: `"{Module}.{Reason}"`, e.g. `Bookings.SlotTaken`.
   `Result<T>` has implicit conversions from both `T` and `Error`, so handlers write `return value;` or `return SomeErrors.X;`.
6. **Idempotency by business keys, not by the inbox.** Commands that create a booking, a match, a seat or a
   check-in carry a client-generated `RequestId`, stored as `(user_id, request_id)` with a payload hash in the
   **same transaction** as the change. Same payload → original result (200). Different payload → 409.
   Consumers are idempotent through unique keys in the database (`tickets.seat_id`,
   `rating_changes (player_id, match_id)`) and conditional `UPDATE ... WHERE status = <expected>`
   (0 rows = already done). The Wolverine inbox only filters short-term duplicates of the same message.
7. **The database enforces invariants** that concurrency can break: exclusion constraint against overlapping
   slots (filtered by active statuses), seat numbers and match capacity, one active SMS code per phone,
   unique keys for idempotency. Code checks give nice errors; constraints give guarantees.
8. **Timers are durable scheduled messages; state is the truth.** Every deadline (hold, booking end, score
   timeout) is a Wolverine scheduled message. The handler re-checks the state with a conditional update and
   does nothing if the transition already happened. Timers fire 60 s after the deadline the user sees.
9. **Money is information only.** Prices are `long` in qəpik (`bigint` in the DB), never `decimal` in storage.
   The price is copied into the booking at hold time and shown to players; nothing is charged in the app.
10. **Time.** Use `TimeProvider` (never `DateTime.UtcNow`). Slots are `tstzrange` `[)` in `timestamptz`;
    each field has an IANA time zone (`Asia/Baku`), opening hours and prices are local time.
    Clients get `expiresAt` plus server time and count down from those.
11. **`CancellationToken` everywhere**, `AsNoTracking` + `.Select(...)` projection for reads, keyset pagination
    for feeds (forum, open matches), `PagedList<T>` with offset only for small admin tables.
12. **Secrets never go into the repo** (it is public): `Jwt:SigningKey`, `Identity:CodePepper`,
    `Identity:AdminPhones`, `Access:TicketKeys` and real phone numbers come from user-secrets or environment variables.
    Tests generate their own values and use fake `+99450000xxxx` numbers.

## Inside a module

```
Modules/Bookings/
  BookingsModule.cs            public static: AddBookings(...), MapBookings(...)
  Domain/                      Booking.cs, BookingErrors.cs, BookingStatus.cs
  Features/                    HoldSlot.cs, CancelBooking.cs — one file per use case
  Data/                        BookingsDbContext.cs, Configurations/, Migrations/
  Consumers/                   Handlers for other modules' integration events
  Timers/                      Scheduled-message handlers (HoldExpired, BookingEnded, ...)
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
- Errors → HTTP: `Validation`/`Problem` → 400 · `Unauthorized` → 401 · `Forbidden` → 403 · `NotFound` → 404 ·
  `Conflict` → 409 · `TooManyRequests` → 429 · `Failure` → 500.
  Endpoints translate only via `result.Match(..., CustomResults.Problem)`.
  Create → 201, idempotent replay → 200, void command → 204, eventually consistent action → 202.
  A client that is ahead of an event gets 409 `{Module}.NotReady` and retries (max 3, 300 ms).
- CORS: web origins from `Cors:WebOrigins`, with credentials (the refresh cookie).
- Rate limiting (built-in ASP.NET Core limiter, per user; per IP and per phone for auth): SMS codes,
  code checks, slot holds, joining matches, forum posts.
  At most one `Held` booking per player (unique index + advisory lock in `HoldSlot`).

## Auth and identity

Our own auth in the Identity module, no Keycloak, no passwords. Every role signs in with a `+994` number
and a 6-digit SMS code (a logging stub in Development and Testing). Codes and refresh tokens are stored only
as hashes (codes as HMAC with a secret pepper); attempts are limited per code, per phone and per IP.
Access token: JWT (HS256), 15 min. Refresh token: 30 days, rotates on every use; reusing an old one revokes
the whole family. Web gets the refresh token in an HttpOnly cookie, mobile in the response body.
Roles (seeded): `Player`, `Owner`, `Staff`, `CompanyHr`, `Admin`. New users get `Player`; phones listed
in `Identity:AdminPhones` get `Admin`, unless an admin has taken it away.
Access tokens carry the user's `session_version` (claim `ver`); Api checks it on every request through
`IIdentityQueries`. A block, a phone change or a role change raises it and ends access tokens at once.
A timed block ends by its date: ask `User.IsBlockedAt(now)`, never the stored status.
Admin actions on users run through `AdminActions.RunAsync` (lock, reason, `identity.admin_actions` log line).
Endpoints call `.RequireAuthorization()` and, when needed, a policy from `Common.Identity.Policies`.
Handlers on user-owned data filter by `IUserContext.UserId` (or the owner's field/company id).
The player profile (Players) is created after the first sign-in. `experience` never leaves the module, and the rating is
`null` (`isNew`) for everyone, admins included, until 10 rated matches: use `Player.VisibleRating`. Deleting an account anonymises the
profile; history stays by id.

## Dashboard

`GET /admin/dashboard` (A-02) has no module and no tables. Each module counts its own numbers behind its facade (`GetStatsAsync` and
the like), `Api/Dashboard` only joins them. A module that fails or needs more than 3 s gives a null section, the others stay.
Days are Baku days of the start of play; `Confirmed` and `Completed` bookings of matches count. Changes compare with the earlier period as it
was booked at the same moment. A new number goes to the module that owns the data, never into a query in Api.

## Owner panel

The calendar, own bookings, cancelling and closing time are `Bookings/Features/Owner`, prices are `Fields/Features/Prices`. Rights go through
`OwnerGate` on every request: the owner does everything at their complexes, a manager only the calendar, the numbers and own bookings, a
scanner nothing. Another complex is 404, a role that is not enough is 403 `Bookings.OwnerOnly`.
`BookingKind`: `Match`, `Own`, `Championship`. The customer of an own booking (`bookings.own_bookings`) goes only to the owner side: never into
an event, a log or a stored request.
Closed time is a row of `bookings.closings`, not a booking: an hour that becomes free inside it later stays closed. Everything that takes an
hour asks `Closings.ActiveIn` under the lock of the field; the trigger `tr_bookings_not_closed` is the guarantee.
Cancelling (T10) is possible only before the start and never for a championship game (only the admin of the championship moves it). Its rules are
in `CancellationRules`. The captain, the gathering timer, the owner and the admin all take the lock of the field first, so one of them decides.
Players read the reason in `cancelNote` or `closingReason`; the comment of a closing is only for the owner.
Every cancellation, closing and undo is a line in `bookings.actions`.
Prices are a grid per field and day, cut at 12:00, 17:00 and 20:00. `prices_version` guards the form. A booking keeps its price. An hour without
a price is not for sale, only an own booking can take it. Every save is a line in `fields.price_changes`.
Shorter hours forget no price: what lies outside the hours stays in `hour_prices`, is not for sale and not in the form of O-10, and comes back with
the hours. Whoever shows or sells by a price reads it through `PriceGrid.InHours`.

Settings (`Fields/Features/Settings`) are only for the role Owner; another complex or field is 404. Amenities and hours apply at once. Name,
address, district, point and photos are one `ComplexChange` that waits for an admin: at most one per complex, never edited, a new save replaces
it under a new id, so an admin approves only what they have seen. `settings_version` and `fields.version` guard the forms.
Lock order: the row of the complex (`ComplexLock`), then its fields by id. Whoever holds a field never waits for a complex.
Shorter hours and a switched-off field (`is_active`) cancel nothing. Whoever takes an hour asks Fields again under the lock of the field,
because hours, switch and format change under it. Format and roof cannot change while there are coming holds, matches or games.
A new name or address reaches coming matches and games by `FieldDetailsChangedV1`; what is over keeps its names.
Every save and decision is a line in `fields.owner_actions` or `fields.admin_actions`. These logs with `price_changes` are also the history
(`ComplexHistory`): a past day is counted with its own hours, prices and switch, a day before `history_from` with the oldest known ones, and
`exactSince` says so. `UsedTime` is the one definition of occupancy and income for O-04 and O-14.

## Championships

`Draft` → `Registration` → `Closed` → `Running` → `Finished`, or `Cancelled`; `Closed` can go back to `Registration` until the groups are
formed. Days are Baku days, `registration_until` is a whole day. There is one timer message, `DateReached`, and it decides nothing:
`Championship.Advance` does what is due by the dates of now, so a timer of a date that was moved does nothing.
After publishing only names, complexes and dates change (`FieldsLocked`); `version` guards the autosave.
An application holds its players while it waits or is approved: one squad per player per championship. Approved ones have a numbered `place`,
the same guarantee as the seats of a match. An approved application is the participant: games and goals point to it and its squad.
Who leaves the team or is blocked is only shown to the admin (`squadProblems`), never removed.
Groups come from the ratings of the teams and their ids alone (`GroupPlan`), and the ratings used are stored.
Busy complexes are a warning from `IFieldsQueries.GetLoadAsync`, nothing is booked by that.

A game is not a match: no seats, no tickets, no change of player ratings (F52, F53). All games are created with the groups, the play-off too
(`GamePlan`), with empty teams until the results fill them. The hour (60 minutes) is asked from Bookings by events in two steps: `Pending`, then
taken or refused; a refused move keeps the old hour, and every request has a number per game. `team_times` keeps a team out of two games at once,
in all championships. The admin enters results; tables are counted, never stored; after every result `Tournament` fills the next rounds
from all results. A correction that would change a team of a game that has begun is 409 `NextGamePlayed`.
The last result finishes the championship: `Finished` always has its three places (`ck_winner`), there is no call to finish by hand.
Every slot, result, correction and removal is a line in `championships.admin_actions` with the old and the new value.
Teams changes the team ratings by `GameResultChangedV1`: a correction adds a line with the difference, a technical defeat changes nothing.

## Forum

Four fixed sections. The first message of a topic has the id of the topic, so likes, complaints and hiding have one path for both.
Text is plain and stored as typed; the client shows it as text, never as HTML. There is no editing and no deleting by the author.
A review names a complex and needs an entry by QR in a match that is over, on any of its fields (`IAccessQueries.GetPlayedComplexesAsync`);
manual entry does not count. Likes, replies and "popular" are counted, never stored: `TopicQueries.Scored` is the one definition.
A text goes to players only through `ForumViews`: a hidden message is left without text and author, also in quotes and for its author.
A decision closes all open complaints of a message at once. Hiding deletes nothing and only sets `hidden_at`, so showing again brings everything back.
A writing ban stops topics and replies, not likes and complaints, and is not a block of the account.
Only admins pin, at most 3 per section. Every decision and every undo is a line in `community.admin_actions`; the old line stays.

## Files

`IFileStorage` (`Common/Files`) over S3: SeaweedFS in docker-compose and in tests. The bucket is private; bytes leave
only through an endpoint that checks the caller's rights. A photo of a complex is public only after the approval (`photo_uploads` before it). The type is read from the content, never from the name.
Order: put the object, save the row under the lock, delete the object if the row was not saved. A replaced or removed
file is deleted from the storage **after** the commit. Keys: `Files:AccessKey`, `Files:SecretKey` (rule 12); the values
in `appsettings.Development.json` are refused outside Development.

## QR tickets and entry

The QR is `OYNA1.{ticketId}.{code}`, the code is TOTP (8 digits, 15 s, one step of drift). The secret of a ticket is derived from
`Access:TicketKeys:{keyId}` and the ticket id and never stored; a new key gets a higher id, the old one goes when its tickets are over.
A ticket is issued by `SeatTakenV1` and revoked by `SeatReleasedV1`, but scan and confirm also ask Matches for the seat.
Whatever lets a player in, or takes a place from a player who may be in, holds the lock of the player (`Common.Data.Locks`).
Scanning creates a `Scanned` check-in; entry counts only when staff **confirms** the person. Manual entry is
allowed only for a player with a seat in the match and needs a reason.
A unique index allows one confirmed entry per player per booking; entering again is a row with `is_repeat`. Leaving the match
revokes the ticket. Staff rights come from `access.staff` on every request, not from the token.

## Score, rating and disputes

Rules F42 to F51 of `docs/core-booking.md`. The captain of a side sends the score, or, if they did not enter, who joined first of those
who did. A result is `Accepted`, then `Final`: not before 24 h for disputes, 24 h after the match for entries from phones without
internet, and the decision of every dispute (`Matches:DisputeWindow`, `Matches:OfflineEntryWait`; 1 minute in Development).
`MatchResultFinalizedV1` goes out once, at `Final`, so a rating line never has to be taken back. Elo on the average of the sides,
K 48 for the first 10 rated matches, then 24; only entries by QR change, and only when equal numbers entered.
Penalties of 20 for a late leave without a replacement and for a no-show, also without a result. A rating change made while the
player was new (`was_new`) stays hidden for ever. Files of a dispute are seen only by their author and admins.

## Retries and audit

A failed consumer is retried with backoff; after that Wolverine keeps the message in its dead letters.
A replay is safe because of rule 6.
Admin, owner and HR actions write an append-only audit log in the same transaction.

## Tests that must exist (core modules)

- N parallel holds on one slot → exactly one succeeds.
- Both captains at once, a score or a dispute against its timer, two admins → one outcome; the final event twice → one rating line.
- Own bookings, holds and closings at once → an hour has one owner; captain, timer, owner and admin cancel at once → one reason;
  the customer of an own booking is in no answer for players or admins.
- Two admins with one change, an approval against a save of the owner; a hold, an own booking and a game against switching off and shorter hours;
  the format against a hold. Shorten the hours, save prices, lengthen: the old prices are back.
- Race for the last seat of a match, and for the last place of a championship; one player in two squads at once.
- Forum: parallel likes, complaints, repeats and daily limits; two admins with one decision, one undo, one lifted ban; no call of a player
  returns a hidden text; after showing again every answer is as before.
- One team in two games at once, also in two championships; a move of a game against its cancellation; two admins with one result.
- Messages about hours and results of games repeated and in the wrong order → one booking, one change of the rating.
- A deadline or a start that was moved: the old timer changes nothing.
- Repeat with the same `RequestId` → same result; different payload → 409.
- Deadline vs. action with `FakeTimeProvider` (an expired hold is not resurrected by creating the match).
- Auth: code attempts cannot exceed the limit under parallel guesses; parallel refreshes with one token →
  exactly one succeeds; a reused refresh token revokes the family.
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
- Test data: `dotnet run --project src/Api -- --seed` (Development only, safe to repeat): 3 complexes, 7 fields,
  owner `+994500000100`; a company application to review, applicant `+994500000200`; two complete field applications,
  applicants `…0201` and `…0202`;
  20 players with ratings and friends, `+994500000300` to `…0319`; 6 teams of these players; 64 more players
  `+994500000500` to `…0563` in 8 teams of their own; a championship in every status: `…0300` can apply to one (a player of theirs is in another
  squad there), one is an approval away from full, one is ready for the groups, the draft is corporate, the finished league has a winner.
  In the running one the semi-final of `…0300` is tomorrow against "?": the other group waits for one score of a game that is over, and entering it
  live fills the bracket. `--seed` on another day, or after that score, gives this state again. It also repairs championships that
  have groups and no games; 6 matches of the first player and their friends (requests, full with sides, closed, open, no result, not
  gathered) and one that is open for entry now (three are in, `…0318` has no photo); 6 played ones: waits for the score, for the second captain, accepted (final some minutes later), final with a
  late leave and a no-show, a dispute about the score and one about a person; a scanner `+994500000400` and a manager `+994500000401`. When the coming matches, the open one or the registration of a championship are
  over, another `--seed` adds new ones; played ones that wait for something come again after some days. Needs the file storage running.
  The forum has topics in every section, a pinned official one and hidden replies, and five open complaints on three messages: when all are decided,
  another `--seed` adds five new ones. `…0316` has a writing ban, `…0300` can review Nəsimi Park only, `…0319` nothing.
  Tomorrow at Yasamal Arena (`…0100`) the calendar has every state: gathering, full, held (again with every `--seed`, for 10 minutes), a game,
  a weekly own booking of four dates at 18:00 on `…0101`, and `…0103` closed from 13:00 to 16:00.
  `…0203` (№3 of Nəsimi Park) is switched off and has one coming own booking. Two changes wait on A-03: the address of Nəsimi Park, the name and
  photo of Xətai Sport; when one is decided, another `--seed` sends the next. 28 old matches on `…0102` with entries and 8 no-shows change no rating.
  Before its host starts, `--seed` settles old demo matches that nobody scanned, so that they block no players.
  Also ordinary bookings without matches for A-02 and O-14, from 180 days back to 6 days ahead; on the coming days
  18:00 to 23:00 stays free on `…0102` and `…0201`, for a booking shown live.
- Local secrets: `dotnet user-secrets set ... --project src/Api` (see `docs/devlog.md` for the list).

## Skills

`/add-module` (new business area) · `/add-feature` (use case) · `/oyna-review` (convention review before commit).
