using System.ComponentModel;
using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Common.Validation;
using Community.Data;
using Community.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Community.Features.Admin;

/// <summary>GET /admin/forum/complaints: the list of A-14, one item per message. The tab Hidden has no screen: it finds what can be undone.</summary>
internal static class ListComplaints
{
    internal enum Tab
    {
        Open,
        Hidden,
    }

    internal sealed record Item(
        Guid MessageId,
        Guid TopicId,
        bool IsTopic,
        string Section,
        string Title,
        string Reason,
        int Complaints,
        DateTimeOffset FirstAt);

    internal sealed record Response(IReadOnlyList<Item> Items, int Page, int PageSize, int Total, int OpenComplaints);

    internal sealed record Query(string Tab, int Page, int PageSize) : IQuery<Response>;

    internal sealed class Handler(CommunityDbContext db) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (ExactEnum.Parse<Tab>(query.Tab) is not { } tab)
            {
                return Error.Validation("Validation.Tab", $"The tab is one of: {string.Join(", ", Enum.GetNames<Tab>())}.");
            }

            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            // A message that was hidden twice: only the complaints of the last decision.
            var complaints = tab == Tab.Open
                ? db.Complaints.Where(c => c.Decision == null)
                : db.Complaints.Where(c => c.Decision == ComplaintDecision.Hidden
                    && db.Messages.Any(m => m.Id == c.MessageId && m.HiddenAt == c.DecidedAt));
            var groups = complaints.GroupBy(c => c.MessageId)
                .Select(g => new { MessageId = g.Key, Count = g.Count(), FirstAt = g.Min(c => c.At), DecidedAt = g.Max(c => c.DecidedAt) });
            var ordered = tab == Tab.Open
                ? groups.OrderByDescending(g => g.Count).ThenBy(g => g.FirstAt).ThenBy(g => g.MessageId)
                : groups.OrderByDescending(g => g.DecidedAt).ThenBy(g => g.MessageId);
            var page = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);

            var ids = page.Select(g => g.MessageId).ToList();
            var topics = await (from message in db.Messages.AsNoTracking()
                                join topic in db.Topics on message.TopicId equals topic.Id
                                where ids.Contains(message.Id)
                                select new { message.Id, Topic = topic })
                .ToDictionaryAsync(m => m.Id, m => m.Topic, cancellationToken);
            var reasons = (await complaints.Where(c => ids.Contains(c.MessageId))
                    .Select(c => new { c.MessageId, c.Reason }).ToListAsync(cancellationToken))
                .ToLookup(c => c.MessageId, c => c.Reason);

            return new Response(
                [
                    .. page.Select(g => new Item(
                        g.MessageId, topics[g.MessageId].Id, g.MessageId == topics[g.MessageId].Id, topics[g.MessageId].Section.ToString(),
                        topics[g.MessageId].Title, ReasonCount.Of(reasons[g.MessageId])[0].Reason, g.Count, g.FirstAt)),
                ],
                query.Page,
                query.PageSize,
                await groups.CountAsync(cancellationToken),
                await db.Complaints.CountAsync(c => c.Decision == null, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ForumRoutes.AdminComplaints, async (
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("Open or Hidden")] string tab = nameof(Tab.Open),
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
