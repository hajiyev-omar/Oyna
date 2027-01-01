using Bookings.Contracts;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using Community.Contracts;
using Companies.Contracts;
using Fields.Contracts;
using Identity.Contracts;
using Matches.Contracts;
using SharedKernel;

namespace Api.Dashboard;

/// <summary>
/// GET /admin/dashboard: screen A-02 and the badges of the admin menu. It has no module and no data: every module answers for its
/// own numbers through its facade, and Api puts them together. What the numbers mean is in docs/api/dashboard.yaml.
/// </summary>
internal static partial class GetDashboard
{
    /// <summary>A section is null when its module failed or was too slow.</summary>
    internal sealed record Response(
        DateTimeOffset ServerTime,
        DateOnly Today,
        BookingsSection? Bookings,
        FieldsSection? Fields,
        CompaniesSection? Companies,
        DisputesSection? Disputes,
        ForumSection? Forum,
        SmsSection? Sms);

    internal sealed record BookingsSection(
        int Today, int? TodayChangePercent, long MonthTurnoverMinor, int? TurnoverChangePercent, IReadOnlyList<Day> Days);

    internal sealed record Day(DateOnly Date, int Count);

    internal sealed record FieldsSection(int Active, int ActiveChange, int WaitingApplications, int WaitingChanges);

    internal sealed record CompaniesSection(int WaitingApplications);

    internal sealed record DisputesSection(int Open);

    internal sealed record ForumSection(int OpenComplaints);

    internal sealed record SmsSection(int Sent, int Confirmed);

    internal sealed record Query : IQuery<Response>;

    internal sealed partial class Handler(
        IBookingsQueries bookings,
        IFieldsQueries fields,
        ICompaniesQueries companies,
        IMatchesQueries matches,
        ICommunityQueries community,
        IIdentityQueries identity,
        TimeProvider clock,
        ILogger<Handler> logger) : IQueryHandler<Query, Response>
    {
        private static readonly TimeSpan SectionLimit = TimeSpan.FromSeconds(3);

        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var today = BakuTime.DateOf(now);

            // Together: each module has its own DbContext.
            var booked = SectionAsync("bookings", async token => Of(await bookings.GetStatsAsync(now, token)), cancellationToken);
            var active = SectionAsync("fields", async token => Of(await fields.GetStatsAsync(now, token)), cancellationToken);
            var waiting = SectionAsync(
                "companies", async token => new CompaniesSection(await companies.CountWaitingApplicationsAsync(token)), cancellationToken);
            var open = SectionAsync(
                "disputes", async token => new DisputesSection(await matches.CountOpenDisputesAsync(token)), cancellationToken);
            var complaints = SectionAsync(
                "forum", async token => new ForumSection(await community.CountOpenComplaintsAsync(token)), cancellationToken);
            var sms = SectionAsync("sms", async token => Of(await identity.GetSmsStatsAsync(today, token)), cancellationToken);

            return new Response(now, today, await booked, await active, await waiting, await open, await complaints, await sms);
        }

        /// <summary>One broken or slow module must not hide the numbers of the others.</summary>
        private async Task<T?> SectionAsync<T>(string name, Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
            where T : class
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(SectionLimit);
            try
            {
                return await read(limit.Token);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogUnavailable(logger, name, exception);
                return null;
            }
        }

        private static BookingsSection Of(BookingStats stats)
        {
            var today = stats.Days[^1].Count;
            return new BookingsSection(
                today,
                ChangePercent(today, stats.TodayBefore),
                stats.TurnoverMinor,
                ChangePercent(stats.TurnoverMinor, stats.TurnoverBefore),
                [.. stats.Days.Select(d => new Day(d.Date, d.Count))]);
        }

        private static FieldsSection Of(FieldStats stats) =>
            new(stats.Active, stats.Active - stats.ActiveBefore, stats.WaitingApplications, stats.WaitingChanges);

        private static SmsSection Of(SmsStats stats) => new(stats.Sent, stats.Confirmed);

        [LoggerMessage(Level = LogLevel.Error, Message = "The dashboard has no section {Section}")]
        private static partial void LogUnavailable(ILogger logger, string section, Exception exception);
    }

    /// <summary>Whole percent, a half goes away from zero. Null when there is nothing to compare with.</summary>
    internal static int? ChangePercent(long now, long before) =>
        before == 0 ? null : (int)Math.Round((now - before) * 100m / before, MidpointRounding.AwayFromZero);

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/dashboard", async (IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Admin: dashboard")
                .RequireAuthorization(Policies.Admin)
                .Produces<Response>()
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden);
    }
}
