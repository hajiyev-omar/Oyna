using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>
/// GET /scanner/complexes/{id}/matches (S-01, S-04) and /offline-list (S-01b), which adds the ticket of every player so that
/// the phone can check codes without internet.
/// </summary>
internal static class GetScannerDay
{
    internal sealed record Query(Guid UserId, Guid ComplexId, bool WithTickets) : IQuery<DayDto>;

    internal sealed class Handler(StaffGate staff, IFieldsQueries fields, ScannerDays days) : IQueryHandler<Query, DayDto>
    {
        public async Task<Result<DayDto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var member = await staff.RequireAsync(query.UserId, query.ComplexId, cancellationToken);
            if (member.IsFailure)
            {
                return member.Error;
            }

            var complex = (await fields.GetComplexesAsync([query.ComplexId], cancellationToken)).Single();
            return await days.LoadAsync(complex, query.WithTickets, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            Map(app, "matches", withTickets: false);
            Map(app, "offline-list", withTickets: true);
        }

        private static void Map(IEndpointRouteBuilder app, string route, bool withTickets) =>
            app.MapGet($"{ScannerRoutes.Complexes}/{{id:guid}}/{route}", async (
                    Guid id,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<Query, DayDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id, withTickets), cancellationToken);
                    http.Response.Headers.CacheControl = "private, no-store";
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForScanner()
                .Produces<DayDto>();
    }
}
