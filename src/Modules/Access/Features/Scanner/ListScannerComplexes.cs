using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>GET /scanner/complexes (S-00): where the caller works.</summary>
internal static class ListScannerComplexes
{
    internal sealed record Query(Guid UserId) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<Item> Items);

    internal sealed record Item(Guid Id, string Name, string Role, int FieldCount, int MatchesToday);

    internal sealed class Handler(StaffGate staff, IFieldsQueries fields, ScannerDays days, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var roles = (await staff.AllOfAsync(query.UserId, cancellationToken)).ToLookup(s => s.ComplexId, s => s.Role);
            var complexes = await fields.GetComplexesAsync([.. roles.Select(r => r.Key)], cancellationToken);
            var today = await days.TodayAsync(
                [.. complexes.SelectMany(c => c.Fields.Select(f => f.Id))], clock.GetUtcNow(), cancellationToken);
            return new Response(
            [
                .. complexes.Select(c => new Item(
                    c.Id, c.Name, roles[c.Id].Max().ToString(), c.Fields.Count,
                    today.Count(m => c.Fields.Any(f => f.Id == m.FieldId)))),
            ]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ScannerRoutes.Complexes, async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForScanner()
                .Produces<Response>();
    }
}
