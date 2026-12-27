using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Championships.Data;
using Championships.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Contracts;

namespace Championships.Features.Applications;

/// <summary>POST /championships/{id}/applications (M-44). Only the captain, and the captain does not have to play.</summary>
internal static class ApplyToChampionship
{
    internal sealed record Request(
        [property: Description("New for every form, the same for a repeat")] Guid RequestId,
        Guid TeamId,
        [property: Description("Exactly squadSize different players of the team")] IReadOnlyList<Guid>? PlayerIds);

    internal sealed record Command(Guid UserId, Guid ChampionshipId, Guid RequestId, Guid TeamId, IReadOnlyList<Guid> PlayerIds)
        : ICommand<Response>
    {
        /// <summary>To tell a repeated request from another one with the same id. The order of the players does not matter.</summary>
        public byte[] Hash() =>
            SHA256.HashData(Encoding.UTF8.GetBytes($"{ChampionshipId} {TeamId} {string.Join(' ', PlayerIds.Order())}"));
    }

    internal sealed record Response(bool Created, MyApplicationView Application);

    internal sealed record Stored(Guid ApplicationId);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.PlayerIds).Must(p => p.Count is > 0 and <= ChampionshipForm.MaxSquad && p.Distinct().Count() == p.Count)
                .WithMessage($"1 to {ChampionshipForm.MaxSquad} different players.");
        }
    }

    internal sealed class Handler(ChampionshipsDbContext db, ChampionshipStore store, ITeamsQueries teams)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var hash = command.Hash();
            if (await ReplayAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            // Before the lock, which is short this way. Who leaves the team in between is shown to the admin, as everybody who leaves later.
            var team = (await teams.GetCardsAsync([command.TeamId], cancellationToken)).GetValueOrDefault(command.TeamId);
            Result<Response>? answer = null;
            var result = await store.ChangeAsync(command.ChampionshipId, async (championship, now) =>
            {
                answer = await ReplayAsync(command, hash, cancellationToken);   // a parallel repeat was faster
                if (answer is not null)
                {
                    return answer;
                }

                var application = await ApplyAsync(championship, team, command, now, cancellationToken);
                if (application.IsFailure)
                {
                    return application;
                }

                db.Requests.Store(
                    command.UserId, command.RequestId, hash, StatusCodes.Status201Created, new Stored(application.Value.Id), now);
                answer = new Response(Created: true, MyApplicationView.Of(application.Value));
                return Result.Success();
            }, cancellationToken);
            return result.IsFailure ? result.Error : answer!;
        }

        private async Task<Result<Application>> ApplyAsync(
            Championship championship, TeamCard? team, Command command, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (championship.Status == ChampionshipStatus.Draft)
            {
                return ChampionshipsErrors.NotFound;
            }

            if (team?.CaptainId != command.UserId)
            {
                return ChampionshipsErrors.NotCaptain;
            }

            var entries = await db.EntriesAsync([championship.Id], [team], cancellationToken);
            var (requirements, obstacle) = entries.Check(championship, team, now);
            switch (obstacle)
            {
                case ApplyObstacle.RegistrationClosed:
                    return ChampionshipsErrors.RegistrationClosed;
                case ApplyObstacle.AlreadyApplied:
                    return ChampionshipsErrors.AlreadyApplied;
                case ApplyObstacle.Full:
                    return ChampionshipsErrors.Full;
                case ApplyObstacle.RequirementsNotMet:
                    return ChampionshipsErrors.RequirementsNotMet([.. requirements.Where(r => !r.IsMet).Select(r => r.Code.ToString())]);
            }

            if (command.PlayerIds.Count != championship.SquadSize)
            {
                return ChampionshipsErrors.SquadSize;
            }

            if (command.PlayerIds.Except(team.Players).ToList() is { Count: > 0 } strangers)
            {
                return ChampionshipsErrors.NotInTeam(strangers);
            }

            if (command.PlayerIds.Intersect(entries.TakenFrom(championship.Id, team)).ToList() is { Count: > 0 } taken)
            {
                return ChampionshipsErrors.PlayerTaken(taken);
            }

            var application = Application.Create(Guid.NewGuid(), championship, team.Id, command.UserId, command.PlayerIds, now);
            db.Applications.Add(application);
            return application;
        }

        /// <summary>Null when this request has not made an application.</summary>
        private async Task<Result<Response>?> ReplayAsync(Command command, byte[] hash, CancellationToken cancellationToken)
        {
            var stored = await db.Requests.FindStoredAsync<Stored>(
                command.UserId, command.RequestId, hash, ChampionshipsErrors.RequestIdReused, cancellationToken);
            return stored is null ? null
                : stored.IsFailure ? stored.Error
                : new Response(Created: false, MyApplicationView.Of(await db.Applications.AsNoTracking()
                    .Include(a => a.Squad)
                    .SingleAsync(a => a.Id == stored.Value.ApplicationId, cancellationToken)));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.One}/applications", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.RequestId, request.TeamId, request.PlayerIds ?? []);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created
                            ? Results.Created($"/api/v1/{ChampionshipRoutes.Championships}/{id}?teamId={r.Application.TeamId}", r.Application)
                            : Results.Ok(r.Application),
                        CustomResults.Problem);
                })
                .ForPlayers()
                .RequireRateLimiting(RateLimitPolicies.TeamRequests)
                .Produces<MyApplicationView>()
                .Produces<MyApplicationView>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
