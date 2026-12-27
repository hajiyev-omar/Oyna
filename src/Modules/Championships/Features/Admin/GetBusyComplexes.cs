using System.Globalization;
using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Messaging;
using Common.Text;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>GET /admin/championships/{id}/busy: the red line of A-12. A warning only, and apart from the autosave because it is slower.</summary>
internal static class GetBusyComplexes
{
    internal sealed record Period(DateOnly Date, string From, string To, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

    internal sealed record Item(Guid Id, string Name, bool IsHidden, bool HasField, IReadOnlyList<Period> Periods);

    internal sealed record Response(DateOnly? CheckedUntil, IReadOnlyList<Item> Complexes);

    internal sealed record Query(Guid Id) : IQuery<Response>;

    internal sealed class Handler(ChampionshipsDbContext db, IFieldsQueries fields) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var championship = await db.Championships.AsNoTracking().SingleOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
            if (championship is null)
            {
                return ChampionshipsErrors.NotFound;
            }

            if (championship is not { Format: { } format, StartsOn: { } from, EndsOn: { } to, ComplexIds.Count: > 0 })
            {
                return new Response(null, []);
            }

            var load = await fields.GetLoadAsync(championship.ComplexIds, format, from, to, cancellationToken);
            return new Response(
                load.CheckedUntil,
                [
                    .. load.Complexes.Select(c => new Item(
                        c.Id,
                        c.Name,
                        c.IsHidden,
                        c.HasField,
                        [.. c.Periods.Select(p => new Period(p.Day, Time(p.StartsAt), Time(p.EndsAt), p.StartsAt, p.EndsAt))])),
                ]);
        }

        private static string Time(DateTimeOffset at) => BakuTime.Local(at).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{ChampionshipRoutes.AdminOne}/busy", async (
                    Guid id, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
