using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>PUT /players/me: name, position and district. The experience cannot be changed.</summary>
internal static class UpdateMyProfile
{
    internal sealed record Request(
        string Name,
        [property: AllowedValues("Goalkeeper", "Defender", "Midfielder", "Forward")] string Position,
        [property: Description("A district of Baku, e.g. Yasamal")] string District);

    internal sealed record Command(Guid UserId, string Name, string Position, string District) : ICommand<MyProfile>, IProfileForm;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => Include(new ProfileFormRules());
    }

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options) : ICommandHandler<Command, MyProfile>
    {
        public async Task<Result<MyProfile>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                var player = await PlayerLock.ByIdAsync(db, command.UserId, cancellationToken);
                if (player is null)
                {
                    return PlayersErrors.ProfileNotFound;
                }

                player.Update(command.Name, Enum.Parse<Position>(command.Position), command.District);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return (await MyProfile.LoadAsync(db, command.UserId, options.Value.NewMatches, cancellationToken))!;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(PlayerRoutes.Me, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, MyProfile> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, request.Name, request.Position, request.District);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<MyProfile>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
