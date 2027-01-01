using System.ComponentModel;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Bookings.Features.Owner;

internal sealed record FieldDto(Guid Id, string Name, [property: Description("5x5, 6x6, 7x7, 8x8 or 11x11")] string Format, bool IsActive)
{
    public static FieldDto Of(ComplexField field) => new(field.Id, field.Name, field.Format, field.IsActive);
}

/// <summary>GET /owner/workplaces: the selector of the owner panel, for owners and managers.</summary>
internal static class ListWorkplaces
{
    internal sealed record Query(Caller Caller) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<Item> Items);

    internal sealed record Item(
        Guid Id, string Name, string Address, [property: Description("Owner or Manager")] string MyRole, IReadOnlyList<FieldDto> Fields);

    internal sealed class Handler(OwnerGate gate) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken) => new Response(
        [
            .. (await gate.AllAsync(query.Caller, cancellationToken)).Select(p => new Item(
                p.Complex.Id, p.Complex.Name, p.Complex.Address, p.Actor.Role.ToString(),
                [.. p.Complex.Fields.OrderBy(f => f.Position).Select(FieldDto.Of)])),
        ]);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(OwnerRoutes.Workplaces, async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.ToCaller()), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Response>();
    }
}
