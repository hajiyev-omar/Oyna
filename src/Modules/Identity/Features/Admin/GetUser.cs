using Access.Contracts;
using Common.Endpoints;
using Common.Messaging;
using Identity.Data;
using Identity.Domain;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Contracts;
using SharedKernel;

namespace Identity.Features.Admin;

/// <summary>GET /admin/users/{id}: the card of screens A-07 and A-08: what Identity knows, and the profile from Players.</summary>
internal static class GetUser
{
    internal sealed record Block(string? Reason, DateTimeOffset? Since, DateTimeOffset? Until, int? NoShows);

    internal sealed record Warning(string Reason, DateTimeOffset Since);

    internal sealed record PhoneRecord(string Phone, DateTimeOffset Since, DateTimeOffset? Until);

    internal sealed record UpcomingMatch(Guid Id, DateTimeOffset StartsAt, string ComplexName, string FieldName, bool IsCaptain);

    internal sealed record Card(
        Guid Id,
        long Number,
        string Phone,
        IReadOnlyList<string> Roles,
        string Status,
        DateTimeOffset CreatedAt,
        Block? Block,
        Warning? Warning,
        DateTimeOffset? LoginLockedUntil,
        IReadOnlyList<PhoneRecord> PhoneHistory,
        DateTimeOffset ServerTime,
        AdminPlayer? Player,
        IReadOnlyList<UpcomingMatch> UpcomingMatches,
        UserHistory History);

    internal sealed record Query(Guid UserId) : IQuery<Card>;

    internal sealed class Handler(
        IdentityDbContext db,
        IPlayersQueries players,
        IMatchesQueries matches,
        IAccessQueries access,
        TimeProvider clock,
        IOptions<IdentityOptions> options)
        : IQueryHandler<Query, Card>
    {
        public async Task<Result<Card>> Handle(Query query, CancellationToken cancellationToken)
        {
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == query.UserId, cancellationToken);
            if (user is null)
            {
                return IdentityErrors.AccountNotFound;
            }

            var now = clock.GetUtcNow();
            var window = await OtpLedger.LastHourAsync(db, user.Phone, now, cancellationToken);
            DateTimeOffset? lockedUntil = window.Failures >= options.Value.FailedVerifiesPerPhonePerHour
                ? now + OtpLedger.UntilWindowFrees(window, now)
                : null;

            var changes = await db.PhoneChanges.AsNoTracking()
                .Where(c => c.UserId == user.Id)
                .OrderBy(c => c.ChangedAt)
                .ToListAsync(cancellationToken);
            var history = new List<PhoneRecord>();
            var since = user.CreatedAt;
            foreach (var change in changes)
            {
                history.Add(new PhoneRecord(Phone.MaskForAdmin(change.OldPhone), since, change.ChangedAt));
                since = change.ChangedAt;
            }

            history.Add(new PhoneRecord(Phone.MaskForAdmin(user.Phone), since, Until: null));
            history.Reverse();

            var profiles = await players.GetSummariesAsync([user.Id], cancellationToken);
            return new Card(
                user.Id,
                user.Number,
                Phone.MaskForAdmin(user.Phone),
                await UserRoles.OfAsync(db, user.Id, cancellationToken),
                AdminStatus.Of(user, now),
                user.CreatedAt,
                user.IsBlockedAt(now) ? new Block(user.BlockReason, user.BlockedAt, user.BlockedUntil, user.BlockNoShows) : null,
                user.WarnedAt is { } warnedAt ? new Warning(user.WarningReason!, warnedAt) : null,
                lockedUntil,
                history,
                now,
                AdminPlayer.Of(profiles.GetValueOrDefault(user.Id)),
                [
                    .. (await matches.GetActiveMatchesAsync(user.Id, cancellationToken))
                        .Select(m => new UpcomingMatch(m.MatchId, m.StartsAt, m.ComplexName, m.FieldName, m.IsCaptain)),
                ],
                await UserHistory.LoadAsync(user.Id, now, matches, access, players, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{AdminRoutes.Users}/{{id:guid}}", async (
                    Guid id,
                    IQueryHandler<Query, Card> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Card>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
