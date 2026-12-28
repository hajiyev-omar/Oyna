# Command template

The real example is `src/Modules/Bookings/Features/HoldSlot.cs`: idempotent, race-safe, with an event and a timer.
Read it before writing such a command. Below is its shape without the details of bookings.
The states, guards and events of the core flow are in `docs/core-booking.md`.

## Feature file

```csharp
namespace Bookings.Features;

/// <summary>T1 of the core document: a player holds a slot while filling in the match.</summary>
internal static class HoldSlot
{
    internal sealed record Request(Guid RequestId, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    internal sealed record Response(Guid BookingId, string Status, DateTimeOffset HoldExpiresAt, DateTimeOffset ServerTime)
    {
        /// <summary>True when the response is a stored one (HTTP 200 instead of 201). Not part of the stored body.</summary>
        [JsonIgnore]
        public bool Replayed { get; init; }
    }

    internal sealed record Command(Guid UserId, Guid RequestId, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
        : ICommand<Response>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.EndsAt).GreaterThan(c => c.StartsAt).WithMessage("The period must end after it starts.");
        }
    }

    internal sealed class Handler(
        BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, ISettingsQueries settings, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            // 1. A retry gets its stored answer, even when the guards below would now say no.
            // 2. Settings and other modules: read once, before the transaction. Store what the row needs.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // 3. Locks, always in this order: player, field, row of the match.
            await db.Database.LockPlayerAsync(command.UserId, cancellationToken);
            await db.Database.LockFieldAsync(command.FieldId, cancellationToken);

            // 4. The stored answer again: a parallel retry may have finished while we waited.
            // 5. The time is read after the locks. Domain rules, then the row and the request in one SaveChanges.
            db.Bookings.Add(booking);
            db.Requests.Store(command.UserId, command.RequestId, hash, 201, response, now);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation("ex_bookings_no_overlap"))
            {
                return BookingErrors.SlotTaken;   // the database decides races
            }

            // 6. Event and timer in the same transaction, sent only after the commit.
            await outbox.PublishAsync(new SlotHeldV1(Guid.NewGuid(), now, booking.Version, booking.Id, /* ... */));
            await outbox.ScheduleAsync(new BookingsModule.HoldExpired(booking.Id), booking.HoldExpiresAt!.Value + Booking.TimerDelay);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return response;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("bookings/holds", async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, request.RequestId, request.FieldId, request.StartsAt, request.EndsAt);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        response => response.Replayed
                            ? Results.Ok(response)
                            : Results.Created($"/api/v1/{GetCurrentHold.Route}", response),
                        CustomResults.Problem);
                })
                .WithTags("Bookings")
                .RequireAuthorization(Policies.Player)
                .RequireRateLimiting(RateLimitPolicies.SlotHolds)
                .Produces<Response>(StatusCodes.Status201Created)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
```

## Idempotency (rule 6)

`{schema}.requests` holds one row per `(user_id, request_id)` with a hash of the payload and the first answer. Map
`IdempotentRequestConfiguration`, read with `db.Requests.FindStoredAsync(...)`, write with `db.Requests.Store(...)`.
Same payload → the stored answer, 200. Other payload → 409. The `RequestId` is never the id of the row it creates.

## Constraints

EF cannot write `EXCLUDE` constraints and triggers: `migrationBuilder.Sql(...)`. Statuses are strings as in the enum:

```sql
ALTER TABLE bookings.bookings ADD CONSTRAINT ex_bookings_no_overlap
    EXCLUDE USING gist (field_id WITH =, period WITH &&) WHERE (status IN ('Held', 'Confirmed', 'Completed'));
```

Take the current filter from the newest migration, not from here.

## Event (`{Module}.Contracts`)

Every event starts with `EventId`, `OccurredAt` and `Version`; references System.* only.

```csharp
public sealed record BookingExpiredV1(Guid EventId, DateTimeOffset OccurredAt, long Version, Guid BookingId);
```

A consumer is an `internal` class in `Consumers/` of its module, with an entry point `Handle{Event}Async` in `{Module}Module` and a
public Wolverine handler in `src/Api/Messaging`: Wolverine needs public types, and a module has only one (rule 1).
After a change run ArchitectureTests: the contract snapshot is compared, then replace `contracts.txt` with `contracts.received.txt`.

## Void command

`ICommand` → the handler returns `Result` → `result.Match(() => Results.NoContent(), CustomResults.Problem)`.

## Ownership

Handlers on user-owned data load with the owner in the filter and answer `NotFound` when there is nothing:
`db.Applications.Where(a => a.ApplicantId == command.UserId)`. Rights of staff come from `access.staff` on every request.
