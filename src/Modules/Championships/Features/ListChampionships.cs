using System.ComponentModel;
using System.Globalization;
using Championships.Data;
using Championships.Domain;
using Championships.Features.Applications;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Contracts;

namespace Championships.Features;

/// <summary>GET /championships: screen M-42.</summary>
internal static class ListChampionships
{
    private const int MaxPageSize = 50;
    private const string DateFormat = "yyyy-MM-dd";

    internal enum Tab
    {
        Active,
        Past,
    }

    internal enum Filter
    {
        All,
        Corporate,
        Suitable,
    }

    internal sealed record Response(IReadOnlyList<ChampionshipCard> Items, string? NextCursor);

    internal sealed record Query(Guid UserId, string Tab, string Filter, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(ChampionshipsDbContext db, ITeamsQueries teams, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (ExactEnum.Parse<Tab>(query.Tab) is not { } tab)
            {
                return Error.Validation("Validation.Tab", $"The tab is one of: {string.Join(", ", Enum.GetNames<Tab>())}.");
            }

            if (ExactEnum.Parse<Filter>(query.Filter) is not { } filter)
            {
                return Error.Validation("Validation.Filter", $"The filter is one of: {string.Join(", ", Enum.GetNames<Filter>())}.");
            }

            if (query.PageSize is < 1 or > MaxPageSize)
            {
                return Error.Validation("Validation.PageSize", $"The page size is 1 to {MaxPageSize}.");
            }

            (DateOnly Day, Guid Id)? last = null;
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecode(query.Cursor, out var text, out var id)
                    || !DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                {
                    return ChampionshipsErrors.InvalidCursor;
                }

                last = (day, id);
            }

            var now = clock.GetUtcNow();
            var found = db.Championships.AsNoTracking();
            if (filter == Filter.Corporate)
            {
                found = found.Where(c => c.CorporateOnly);
            }
            else if (filter == Filter.Suitable)
            {
                var suitable = tab == Tab.Active ? await SuitableAsync(query.UserId, now, cancellationToken) : [];
                found = found.Where(c => suitable.Contains(c.Id));
            }

            var rows = await (tab == Tab.Active ? Active(found, last) : Past(found, last))
                .Take(query.PageSize + 1)
                .ToListAsync(cancellationToken);
            var page = rows.Take(query.PageSize).ToList();
            var approved = await db.ApprovedAsync([.. page.Select(c => c.Id)], cancellationToken);
            var places = await ChampionshipCard.PlacesAsync(teams, page, cancellationToken);
            return new Response(
                [.. page.Select(c => ChampionshipCard.Of(c, approved.GetValueOrDefault(c.Id), places, now))],
                rows.Count > page.Count ? CursorOf(page[^1], tab) : null);
        }

        /// <summary>The next start first.</summary>
        private static IQueryable<Championship> Active(IQueryable<Championship> found, (DateOnly Day, Guid Id)? last)
        {
            found = found.Where(c => c.Status == ChampionshipStatus.Registration
                || c.Status == ChampionshipStatus.Closed || c.Status == ChampionshipStatus.Running);
            if (last is var (day, id))
            {
                found = found.Where(c => c.StartsOn > day || (c.StartsOn == day && c.Id.CompareTo(id) > 0));
            }

            return found.OrderBy(c => c.StartsOn).ThenBy(c => c.Id);
        }

        /// <summary>The last end first.</summary>
        private static IQueryable<Championship> Past(IQueryable<Championship> found, (DateOnly Day, Guid Id)? last)
        {
            found = found.Where(c => c.Status == ChampionshipStatus.Finished || c.Status == ChampionshipStatus.Cancelled);
            if (last is var (day, id))
            {
                found = found.Where(c => c.EndsOn < day || (c.EndsOn == day && c.Id.CompareTo(id) > 0));
            }

            return found.OrderByDescending(c => c.EndsOn).ThenBy(c => c.Id);
        }

        private static string CursorOf(Championship last, Tab tab) => Cursor.Encode(
            (tab == Tab.Active ? last.StartsOn : last.EndsOn)!.Value.ToString(DateFormat, CultureInfo.InvariantCulture), last.Id);

        /// <summary>
        /// Where a team of this captain could apply now. In memory: few championships are open at once, and the rule stays in one place.
        /// </summary>
        private async Task<List<Guid>> SuitableAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var mine = await teams.GetTeamsOfCaptainAsync(userId, cancellationToken);
            if (mine.Count == 0)
            {
                return [];
            }

            var open = await db.Championships.AsNoTracking()
                .Where(c => c.Status == ChampionshipStatus.Registration).ToListAsync(cancellationToken);
            var entries = await db.EntriesAsync([.. open.Select(c => c.Id)], mine, cancellationToken);
            return [.. open.Where(c => mine.Any(t => entries.Check(c, t, now).Obstacle is null)).Select(c => c.Id)];
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChampionshipRoutes.Championships, async (
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("Active or Past")] string tab = nameof(Tab.Active),
                    [Description("All, Corporate or Suitable")] string filter = nameof(Filter.All),
                    [Description("nextCursor of the page before")] string? cursor = null,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, tab, filter, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
