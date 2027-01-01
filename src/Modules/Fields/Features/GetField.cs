using Common.Endpoints;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features;

/// <summary>GET /fields/{id}: one field with its week of hours and prices.</summary>
internal static class GetField
{
    internal sealed record Price(string From, string To, long PricePerHourMinor);

    internal sealed record Day(
        [property: System.Text.Json.Serialization.JsonPropertyName("day")] string Name,
        string OpensAt,
        string ClosesAt,
        IReadOnlyList<Price> Prices);

    internal sealed record Card(
        FieldItem Field, string TimeZone, int SlotStepMinutes, int MinBookingMinutes, IReadOnlyList<Day> Week);

    internal sealed record Query(Guid FieldId) : IQuery<Card>;

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : IQueryHandler<Query, Card>
    {
        public async Task<Result<Card>> Handle(Query query, CancellationToken cancellationToken)
        {
            var complex = await db.Complexes.AsNoTracking()
                .Where(c => db.ForPlayers(clock.GetUtcNow()).Any(f => f.Id == query.FieldId && f.ComplexId == c.Id))
                .Select(c => new { c.TimeZone, c.Hours })
                .SingleOrDefaultAsync(cancellationToken);
            if (complex is null)
            {
                return FieldsErrors.FieldNotFound;
            }

            var prices = PriceGrid.InHours(
                complex.Hours,
                await db.HourPrices.AsNoTracking()
                    .Where(p => p.FieldId == query.FieldId)
                    .OrderBy(p => p.FromMinute)
                    .ToListAsync(cancellationToken));
            var item = (await VisibleFields.LoadAsync(db, [query.FieldId], cancellationToken))[0];

            var week = complex.Hours
                .OrderBy(h => ((int)h.Day + 6) % 7)   // Monday first
                .Select(h => new Day(
                    h.Day.ToString(),
                    LocalHours.Format(h.OpensAt),
                    LocalHours.Format(h.ClosesAt),
                    [.. prices.Where(p => p.Day == h.Day).Select(p => new Price(
                        LocalHours.Format(p.FromMinute), LocalHours.Format(p.ToMinute), p.PricePerHourMinor))]));
            return new Card(item, complex.TimeZone, LocalHours.Step, SlotPricing.MinBookingMinutes, [.. week]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields/{id:guid}", async (
                    Guid id, IQueryHandler<Query, Card> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Fields")
                .AllowAnonymous()
                .Produces<Card>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
