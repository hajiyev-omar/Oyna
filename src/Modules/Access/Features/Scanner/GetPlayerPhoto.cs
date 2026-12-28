using Access.Domain;
using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>
/// GET /scanner/matches/{matchId}/players/{playerId}/photo: only players of the matches of today at a complex of the caller.
/// Every other case is the same 404, so the route tells nothing.
/// </summary>
internal static class GetPlayerPhoto
{
    internal sealed record Query(Guid UserId, Guid MatchId, Guid PlayerId) : IQuery<PlayerPhoto>;

    internal sealed class Handler(
        StaffGate staff, IMatchesQueries matches, IFieldsQueries fields, IPlayersQueries players, TimeProvider clock)
        : IQueryHandler<Query, PlayerPhoto>
    {
        public async Task<Result<PlayerPhoto>> Handle(Query query, CancellationToken cancellationToken)
        {
            var match = await matches.GetRosterAsync(query.MatchId, cancellationToken);
            if (match is null
                || match.Seats.All(s => s.PlayerId != query.PlayerId)
                || !WorkingDay.IsToday(match.StartsAt, match.EntryOpensAt, match.EndsAt, clock.GetUtcNow()))
            {
                return AccessErrors.PhotoNotFound;
            }

            var complexId = (await fields.GetFieldCardAsync(match.FieldId, cancellationToken))!.ComplexId;
            return (await staff.RequireAsync(query.UserId, complexId, cancellationToken)).IsSuccess
                   && await players.OpenPhotoAsync(query.PlayerId, cancellationToken) is { } photo
                ? photo
                : AccessErrors.PhotoNotFound;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("scanner/matches/{matchId:guid}/players/{playerId:guid}/photo", async (
                    Guid matchId,
                    Guid playerId,
                    HttpContext http,
                    IUserContext user,
                    IQueryHandler<Query, PlayerPhoto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, matchId, playerId), cancellationToken);
                    return result.Match(
                        photo =>
                        {
                            http.Response.Headers.XContentTypeOptions = "nosniff";
                            http.Response.Headers.CacheControl = "private, no-store";
                            return Results.Stream(photo.Content, photo.ContentType);
                        },
                        CustomResults.Problem);
                })
                .ForScanner()
                .Produces(StatusCodes.Status200OK, contentType: FileType.Jpeg, additionalContentTypes: [FileType.Png])
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
