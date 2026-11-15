# Command template

> **Note (14 Nov):** this example shows the feature-file shape. Its idempotency shortcut (RequestId = booking Id) and
> its booking fields predate `docs/core-booking-payments.md`. In real code follow CLAUDE.md rule 6 (request store
> `(user_id, request_id)` + payload hash) and the booking states, guards and events from that document.

Example: hold a slot on a field for 10 minutes while the group pays. It is idempotent, race-safe, and notifies other modules.

## Domain (`Domain/`)

```csharp
internal sealed class Booking : Entity
{
    private Booking() { }

    public Guid Id { get; private set; }            // = client RequestId (idempotency key)
    public Guid FieldId { get; private set; }       // Id only — Fields is another module
    public Guid UserId { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public DateTimeOffset HeldUntil { get; private set; }
    public BookingStatus Status { get; private set; }

    public static Result<Booking> Hold(Guid requestId, Guid fieldId, Guid userId,
        DateTimeOffset startsAt, TimeSpan duration, DateTimeOffset now)
    {
        if (startsAt <= now) return BookingErrors.SlotInPast;
        if (duration < TimeSpan.FromHours(1) || duration > TimeSpan.FromHours(3)) return BookingErrors.InvalidDuration;

        var booking = new Booking
        {
            Id = requestId, FieldId = fieldId, UserId = userId,
            StartsAt = startsAt, EndsAt = startsAt + duration,
            HeldUntil = now.AddMinutes(10), Status = BookingStatus.Held
        };
        booking.Raise(new BookingHeldDomainEvent(booking.Id));
        return booking;
    }

    public bool IsSameRequest(Guid fieldId, Guid userId, DateTimeOffset startsAt) =>
        FieldId == fieldId && UserId == userId && StartsAt == startsAt;
}

internal static class BookingErrors
{
    public static readonly Error SlotTaken = Error.Conflict("Bookings.SlotTaken", "This slot is already taken.");
    public static readonly Error SlotInPast = Error.Problem("Bookings.SlotInPast", "The slot must start in the future.");
    public static readonly Error InvalidDuration = Error.Problem("Bookings.InvalidDuration", "A booking lasts 1 to 3 hours.");
    public static readonly Error RequestReused = Error.Conflict("Bookings.RequestReused", "This request ID was used with a different payload.");
}
```

## Constraints (`Data/Configurations/BookingConfiguration.cs` + migration)

The database is the final guard against two players taking the same slot:

```sql
CREATE EXTENSION IF NOT EXISTS btree_gist;
ALTER TABLE bookings.bookings ADD CONSTRAINT ex_bookings_no_overlap
  EXCLUDE USING gist (field_id WITH =, tstzrange(starts_at, ends_at) WITH &&)
  WHERE (status IN ('held', 'confirmed'));
```

Add it with `migrationBuilder.Sql(...)` in the migration. A background job releases expired holds (`Held` → `Expired`).

## Feature file (`Features/HoldSlot.cs`)

```csharp
namespace Bookings.Features;

internal static class HoldSlot
{
    internal sealed record Request(Guid RequestId, Guid FieldId, DateTimeOffset StartsAt, int DurationMinutes);
    internal sealed record Response(Guid BookingId, DateTimeOffset HeldUntil);

    internal sealed record Command(Guid RequestId, Guid UserId, Guid FieldId, DateTimeOffset StartsAt, TimeSpan Duration)
        : ICommand<Response>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.FieldId).NotEmpty();
            RuleFor(c => c.Duration).Must(d => d.TotalMinutes % 30 == 0).WithMessage("Duration must be a multiple of 30 minutes.");
        }
    }

    internal sealed class Handler(IDbContextOutbox<BookingsDbContext> outbox, TimeProvider clock, HybridCache cache)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken ct)
        {
            BookingsDbContext db = outbox.DbContext;

            // 1. Idempotent replay: RequestId is the booking Id.
            Booking? existing = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == command.RequestId, ct);
            if (existing is not null)
            {
                return existing.IsSameRequest(command.FieldId, command.UserId, command.StartsAt)
                    ? new Response(existing.Id, existing.HeldUntil)
                    : BookingErrors.RequestReused;
            }

            // 2. Domain rules.
            Result<Booking> result = Booking.Hold(command.RequestId, command.FieldId, command.UserId,
                command.StartsAt, command.Duration, clock.GetUtcNow());
            if (result.IsFailure) return result.Error;
            Booking booking = result.Value;

            db.Bookings.Add(booking);

            // 3. Integration event in the same transaction (Wolverine outbox).
            await outbox.PublishAsync(new SlotHeldV1(booking.Id, booking.FieldId, booking.StartsAt, booking.EndsAt, booking.HeldUntil));

            // 4. Commit. The database decides races.
            try
            {
                await outbox.SaveChangesAndFlushMessagesAsync(MultiFlushMode.OnlyOnce, ct);
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation())
            {
                return BookingErrors.SlotTaken;
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                // A parallel retry with the same RequestId won. Return its result.
                Booking winner = await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == command.RequestId, ct);
                return winner.IsSameRequest(command.FieldId, command.UserId, command.StartsAt)
                    ? new Response(winner.Id, winner.HeldUntil)
                    : BookingErrors.RequestReused;
            }

            // 5. Cache invalidation after a successful commit.
            await cache.RemoveAsync(BookingsCacheKeys.Schedule(booking.FieldId, DateOnly.FromDateTime(booking.StartsAt.UtcDateTime)), ct);

            return new Response(booking.Id, booking.HeldUntil);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("bookings/holds", async (Request request, IUserContext user,
                    ICommandHandler<Command, Response> handler, CancellationToken ct) =>
                {
                    var command = new Command(request.RequestId, user.UserId, request.FieldId,
                        request.StartsAt, TimeSpan.FromMinutes(request.DurationMinutes));
                    Result<Response> result = await handler.Handle(command, ct);
                    return result.Match(r => Results.Created($"/bookings/{r.BookingId}", r), CustomResults.Problem);
                })
                .WithTags(Tags.Bookings)
                .RequireAuthorization();
    }
}
```

Note: an idempotent replay also returns 201 here for simplicity. If the client must distinguish "created" from
"replayed", return a flag in `Response` and map it to 200.

## Contract (`Bookings.Contracts/SlotHeldV1.cs`)

```csharp
namespace Bookings.Contracts;

public sealed record SlotHeldV1(Guid BookingId, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset HeldUntil);
```

## Void command

`ICommand` → handler returns `Result` → endpoint `result.Match(Results.NoContent, CustomResults.Problem)`.

## Ownership

Handlers acting on user-owned data load with the owner in the filter:
`db.Bookings.SingleOrDefaultAsync(b => b.Id == id && b.UserId == userContext.UserId, ct)` → `NotFound` if null.
Field staff and owners are checked against the field id from their claims, not against `UserId`.
