using System.ComponentModel;
using Common.Endpoints;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;
using SharedKernel;

namespace Fields.Features;

/// <summary>GET /fields/{id}/hours: free and taken hours of a working day (M-14). A hint, the hold decides.</summary>
internal static class GetFieldHours
{
    internal sealed record Response(
        DateOnly Date,
        string TimeZone,
        DateTimeOffset ServerTime,
        int FreeCancellationHours,
        IReadOnlyList<HourSlot> Hours);

    internal sealed record Query(Guid FieldId, string? Date) : IQuery<Response>;

    internal sealed class Handler(FieldsDbContext db, FieldSearch search, ISettingsQueries settings, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var date = FieldFilter.ParseDate(query.Date, now);
            if (date.IsFailure)
            {
                return date.Error;
            }

            var complex = await db.Complexes.AsNoTracking()
                .Where(Complex.VisibleAt(now))
                .Where(c => c.Fields.Any(f => f.Id == query.FieldId))
                .Select(c => new { c.TimeZone, c.Hours })
                .SingleOrDefaultAsync(cancellationToken);
            if (complex is null)
            {
                return FieldsErrors.FieldNotFound;
            }

            var platform = await settings.GetCurrentAsync(cancellationToken);
            var hours = await search.HoursAsync(
                query.FieldId, complex.TimeZone, complex.Hours, date.Value, now, platform.MinLeadMinutes, cancellationToken);
            return new Response(date.Value, complex.TimeZone, now, platform.FreeCancellationHours, hours);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields/{id:guid}/hours", async (
                    Guid id,
                    [Description("Working day, 2026-12-31")] string? date,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id, date), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Fields")
                .AllowAnonymous()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
