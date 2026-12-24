using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Data.Configurations;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>POST /players/me: the profile and the start of its rating (M-05).</summary>
internal static class CreateMyProfile
{
    internal sealed record Request(
        string Name,
        [property: AllowedValues("Goalkeeper", "Defender", "Midfielder", "Forward")] string Position,
        [property: Description("A district of Baku, e.g. Yasamal")] string District,
        [property: AllowedValues("Rare", "Regular", "Club"), Description("Sets the starting rating. Never returned")] string Experience);

    internal sealed record Command(Guid UserId, string Name, string Position, string District, string Experience)
        : ICommand<Response>, IProfileForm;

    internal sealed record Response(bool Created, MyProfile Profile);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            Include(new ProfileFormRules());
            RuleFor(c => c.Experience).Must(e => ExactEnum.Parse<Experience>(e) is not null)
                .WithMessage($"The experience is one of: {string.Join(", ", Enum.GetNames<Experience>())}.");
        }
    }

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var (player, start) = Player.Create(
                command.UserId,
                command.Name,
                Enum.Parse<Position>(command.Position),
                command.District,
                Enum.Parse<Experience>(command.Experience),
                options.Value,
                clock.GetUtcNow());

            var created = !await db.Players.AnyAsync(p => p.Id == command.UserId, cancellationToken);
            if (created)
            {
                db.Players.Add(player);
                db.RatingChanges.Add(start);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex) when (ex.IsUniqueViolation(PlayerConfiguration.PrimaryKey))
                {
                    created = false;   // a parallel request was first
                }
            }

            var profile = (await MyProfile.LoadAsync(db, command.UserId, options.Value.NewMatches, cancellationToken))!;

            // The experience is not compared: the answer would tell what was chosen the first time.
            return (profile.Name, profile.Position, profile.District) == (player.Name, command.Position, command.District)
                ? new Response(created, profile)
                : PlayersErrors.ProfileExists;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(PlayerRoutes.Me, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, request.Name, request.Position, request.District, request.Experience);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/{PlayerRoutes.Me}", r.Profile) : Results.Ok(r.Profile),
                        CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<MyProfile>()
                .Produces<MyProfile>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
