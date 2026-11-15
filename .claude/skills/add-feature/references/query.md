# Query template

Example: the schedule of one field for one day. It is a hot read, so it is cached.

```csharp
namespace Bookings.Features;

internal static class GetFieldSchedule
{
    internal sealed record Query(Guid FieldId, DateOnly Day) : IQuery<Response>;
    internal sealed record Response(Guid FieldId, DateOnly Day, IReadOnlyList<BusySlot> Busy);
    internal sealed record BusySlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Status);

    internal sealed class Handler(BookingsDbContext db, HybridCache cache) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken ct)
        {
            var from = new DateTimeOffset(query.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var to = from.AddDays(1);

            Response response = await cache.GetOrCreateAsync(
                BookingsCacheKeys.Schedule(query.FieldId, query.Day),
                async token =>
                {
                    List<BusySlot> busy = await db.Bookings
                        .AsNoTracking()
                        .Where(b => b.FieldId == query.FieldId
                                    && b.StartsAt < to && b.EndsAt > from
                                    && (b.Status == BookingStatus.Held || b.Status == BookingStatus.Confirmed))
                        .OrderBy(b => b.StartsAt)
                        .Select(b => new BusySlot(b.StartsAt, b.EndsAt, b.Status.ToString()))
                        .ToListAsync(token);
                    return new Response(query.FieldId, query.Day, busy);
                },
                new HybridCacheEntryOptions { Expiration = TimeSpan.FromMinutes(1) },
                cancellationToken: ct);

            return response;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields/{fieldId:guid}/schedule", async (Guid fieldId, DateOnly day,
                    IQueryHandler<Query, Response> handler, CancellationToken ct) =>
                    (await handler.Handle(new Query(fieldId, day), ct)).Match(Results.Ok, CustomResults.Problem))
                .WithTags(Tags.Bookings)
                .RequireAuthorization();
    }
}

internal static class BookingsCacheKeys
{
    internal static string Schedule(Guid fieldId, DateOnly day) => $"bookings:schedule:{fieldId}:{day:yyyy-MM-dd}";
}
```

## Rules

- `AsNoTracking()` + `.Select(...)` to a response record. Never return entities.
- Lists: `PagedList<T>.CreateAsync(query, page, pageSize, ct)` with an explicit `OrderBy`.
- Short expiration on data that changes often (a schedule). Every command that changes the data
  removes the key after commit. That keeps the cache correct; the expiration is only a safety net.
- Queries have no validators. Bad input that would break the query (page size 10 000) is clamped in the handler.
