using System.ComponentModel;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Fields.Features.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features;

/// <summary>GET /owner/complexes: the cards of O-07 and the selector of O-11.</summary>
internal static class ListMyComplexes
{
    internal sealed record Query(Guid OwnerId) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<Item> Items);

    internal sealed record Item(
        Guid Id,
        string Name,
        string Address,
        int FieldCount,
        string District,
        [property: Description("Active or Hidden")] string Status,
        DateTimeOffset? HiddenUntil,
        string? HideReason,
        Guid? PhotoId,
        IReadOnlyList<FieldPart> Fields,
        WaitingPart? WaitingChange,
        RejectionPart? Rejection);

    internal sealed record FieldPart(
        Guid Id,
        string Name,
        [property: Description("5x5, 6x6, 7x7, 8x8 or 11x11")] string Format,
        bool Indoor,
        bool IsActive,
        [property: Description("False: players do not see it")] bool HasPrices);

    internal sealed record WaitingPart(Guid Id, DateTimeOffset SentAt, IReadOnlyList<string> Changed);

    internal sealed record RejectionPart(DateTimeOffset RejectedAt, string Reason, IReadOnlyList<string> Changed);

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var complexes = await db.Complexes.AsNoTracking()
                .Where(c => c.OwnerId == query.OwnerId)
                .Include(c => c.Hours).Include(c => c.Photos).Include(c => c.Fields).ThenInclude(f => f.Prices)
                .OrderBy(c => c.Name).ThenBy(c => c.Id)
                .AsSplitQuery()
                .ToListAsync(cancellationToken);
            var changes = await db.ComplexChanges.LatestOfAsync([.. complexes.Select(c => c.Id)], cancellationToken);
            var now = clock.GetUtcNow();
            return new Response([.. complexes.Select(c => ToItem(c, changes.GetValueOrDefault(c.Id), now))]);
        }

        private static Item ToItem(Complex complex, (ComplexChange? Waiting, ComplexChange? Rejected) change, DateTimeOffset now)
        {
            var hidden = complex.IsHiddenAt(now);
            return new Item(
                complex.Id,
                complex.Name,
                complex.Address,
                complex.Fields.Count,
                complex.District,
                hidden ? "Hidden" : "Active",
                hidden ? complex.HiddenUntil : null,
                hidden ? complex.HideReason : null,
                complex.Photos.MinBy(p => p.Position)?.Id,
                [
                    .. complex.Fields.OrderBy(f => f.Position).Select(f => new FieldPart(
                        f.Id, f.Name, f.Format, f.Indoor, f.IsActive, PriceGrid.InHours(complex.Hours, f.Prices).Count > 0)),
                ],
                change.Waiting is { } waiting ? new WaitingPart(waiting.Id, waiting.SentAt, SettingsView.Names(waiting.Changed)) : null,
                change.Rejected is { } rejected
                    ? new RejectionPart(rejected.ClosedAt!.Value, rejected.Reason!, SettingsView.Names(rejected.Changed))
                    : null);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("owner/complexes", async (
                    IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Owner: complexes")
                .RequireAuthorization(Policies.Owner)
                .Produces<Response>()
                .Produces(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
