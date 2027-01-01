using System.ComponentModel;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Fields.Features.Prices;

/// <summary>POST /owner/complexes/{complexId}/prices/calculate: "Sürətli dəyişiklik" for the form. Saves nothing.</summary>
internal static class CalculatePrices
{
    private const string WeekendPlus10 = "WeekendPlus10";
    private const string CopyToAll = "CopyToAll";

    internal sealed record Request(
        Guid FieldId, [property: Description("WeekendPlus10 or CopyToAll")] string? Change, IReadOnlyList<CellDto>? Cells);

    internal sealed record Query(Guid OwnerId, Guid ComplexId, Request Form) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<FieldGrid> Fields);

    internal sealed record FieldGrid(Guid FieldId, IReadOnlyList<CellDto> Cells);

    internal sealed class Handler(FieldsDbContext db) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.FindOwnAsync(query.ComplexId, query.OwnerId, cancellationToken) is not { } complex)
            {
                return FieldsErrors.ComplexNotFound;
            }

            var form = query.Form;
            if (complex.Fields.All(f => f.Id != form.FieldId))
            {
                return FieldsErrors.FieldNotFound;
            }

            if (form.Change is not (WeekendPlus10 or CopyToAll))
            {
                return Error.Validation("Validation.Change", "The change is WeekendPlus10 or CopyToAll.");
            }

            if (form.Cells is not { Count: <= PriceGrid.MaxCells } || form.Cells.Any(c => c is null))
            {
                return Error.Validation("Validation.Cells", $"At most {PriceGrid.MaxCells} cells.");
            }

            if (CellDto.Parse(complex.Hours, form.Cells) is not { } cells)
            {
                return FieldsErrors.PricesInvalid;
            }

            return new Response(form.Change == WeekendPlus10
                ? [new FieldGrid(form.FieldId, ToDtos(PriceGrid.WeekendPlus10(cells)))]
                : [.. complex.Fields.Where(f => f.Id != form.FieldId).OrderBy(f => f.Position).Select(f => new FieldGrid(f.Id, ToDtos(cells)))]);
        }

        private static IReadOnlyList<CellDto> ToDtos(IEnumerable<PriceCell> cells) => [.. cells.Select(CellDto.Of)];
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{PriceRoutes.Prices}/calculate", async (
                    Guid complexId,
                    Request request,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, complexId, request), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwners()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
