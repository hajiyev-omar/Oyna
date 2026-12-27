using System.ComponentModel;
using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features.Disputes.Admin;

/// <summary>GET /admin/disputes: screen A-09.</summary>
internal static class ListDisputes
{
    private const string Open = "Open";
    private const string Decided = "Decided";

    internal sealed record Item(
        Guid Id,
        long Number,
        string Kind,
        DisputeMatchDto Match,
        OpenerDto OpenedBy,
        DateTimeOffset OpenedAt,
        DateTimeOffset DueAt,
        string? Decision,
        DateTimeOffset? DecidedAt);

    internal sealed record Response(IReadOnlyList<Item> Items, int Page, int PageSize, int Total, int OpenCount);

    internal sealed record Query(string Tab, int Page, int PageSize) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, IPlayersQueries players) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            IOrderedQueryable<Dispute> tab;
            switch (query.Tab)
            {
                case Open:
                    tab = db.Disputes.Where(d => d.Decision == null).OrderBy(d => d.OpenedAt).ThenBy(d => d.Id);
                    break;
                case Decided:
                    tab = db.Disputes.Where(d => d.Decision != null).OrderByDescending(d => d.DecidedAt).ThenByDescending(d => d.Number);
                    break;
                default:
                    return Error.Validation("Validation.Tab", $"The tab is {Open} or {Decided}.");
            }

            var rows = await tab.AsNoTracking()
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(d => new
                {
                    Dispute = d,
                    Match = db.Matches.Single(m => m.Id == d.MatchId),
                    Side = db.Seats
                        .Where(s => s.MatchId == d.MatchId && s.PlayerId == d.OpenedBy && s.Status == SeatStatus.Taken)
                        .Select(s => s.Side).Single(),
                })
                .ToListAsync(cancellationToken);
            var openCount = await db.Disputes.CountAsync(d => d.Decision == null, cancellationToken);
            var total = query.Tab == Open ? openCount : await db.Disputes.CountAsync(d => d.Decision != null, cancellationToken);
            var summaries = await players.GetSummariesAsync([.. rows.Select(r => r.Dispute.OpenedBy)], cancellationToken);

            return new Response(
                [
                    .. rows.Select(r => new Item(
                        r.Dispute.Id, r.Dispute.Number, r.Dispute.Kind.ToString(), DisputeMatchDto.Of(r.Match),
                        OpenerDto.Of(r.Dispute, r.Match, r.Side, summaries), r.Dispute.OpenedAt, r.Dispute.DueAt,
                        r.Dispute.Decision?.ToString(), r.Dispute.DecidedAt)),
                ],
                query.Page, query.PageSize, total, openCount);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(DisputeRoutes.Admin, async (
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("Open or Decided")] string tab = Open,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(tab, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
