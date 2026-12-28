using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharedKernel;

namespace Matches.Features.Joining;

/// <summary>GET and POST /matches/{id}/invite-link (M-19). Any player of the match can share it, the captain can replace it.</summary>
internal static class InviteLink
{
    internal sealed record Response(string Code, string Url)
    {
        public static Response Of(string code, MatchesOptions options) =>
            new(InviteCodes.Prefix + code, options.InviteUrl + InviteCodes.Prefix + code);
    }

    internal sealed record Query(Guid UserId, Guid MatchId) : IQuery<Response>;

    internal sealed record ReplaceCommand(Guid UserId, Guid MatchId) : ICommand<Response>;

    internal sealed class QueryHandler(MatchesDbContext db, IOptions<MatchesOptions> options) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var match = await db.Matches.AsNoTracking()
                .Where(m => m.Id == query.MatchId)
                .Select(m => new
                {
                    m.InviteCode,
                    IsMember = db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == query.UserId && s.Status == SeatStatus.Taken),
                })
                .SingleOrDefaultAsync(cancellationToken);
            return match is null ? MatchesErrors.MatchNotFound
                : match.IsMember ? Response.Of(match.InviteCode, options.Value)
                : MatchesErrors.NotInMatch;
        }
    }

    internal sealed class ReplaceHandler(MatchStore store, IOptions<MatchesOptions> options, TimeProvider clock)
        : ICommandHandler<ReplaceCommand, Response>
    {
        public async Task<Result<Response>> Handle(ReplaceCommand command, CancellationToken cancellationToken)
        {
            var code = InviteCodes.New();
            var result = await store.ChangeAsync(command.MatchId, playerId: null, lobby =>
            {
                if (lobby.CheckCaptain(command.UserId, clock.GetUtcNow()) is { } refused)
                {
                    return Task.FromResult<Result>(refused);
                }

                lobby.Match.InviteCode = code;
                return Task.FromResult(Result.Success());
            }, cancellationToken);
            return result.IsSuccess ? Response.Of(code, options.Value) : result.Error;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet($"{MatchRoutes.One}/invite-link", async (
                    Guid id, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces<Response>();

            app.MapPost($"{MatchRoutes.One}/invite-link", async (
                    Guid id, IUserContext user, ICommandHandler<ReplaceCommand, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new ReplaceCommand(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status409Conflict);
        }
    }
}
