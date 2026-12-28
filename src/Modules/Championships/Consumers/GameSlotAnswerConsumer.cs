using Bookings.Contracts;
using Championships.Data;
using Championships.Domain;
using SharedKernel;

namespace Championships.Consumers;

/// <summary>What Bookings says about the hour of a game. An answer to an earlier request, or a repeated one, changes nothing.</summary>
internal sealed class GameSlotAnswerConsumer(GameStore games)
{
    public Task HandleAsync(GameSlotTakenV1 message, CancellationToken cancellationToken) =>
        AnswerAsync(message.GameId, message.Version, problem: null, cancellationToken);

    public Task HandleAsync(GameSlotRefusedV1 message, CancellationToken cancellationToken) =>
        AnswerAsync(message.GameId, message.Version, Enum.Parse<SlotProblem>(message.Reason), cancellationToken);

    private Task AnswerAsync(Guid gameId, long requestNo, SlotProblem? problem, CancellationToken cancellationToken) =>
        games.ChangeGameAsync(gameId, (tournament, game, _) =>
        {
            tournament.Answer(game, requestNo, problem);
            return Result.Success();
        }, cancellationToken);
}
