using Bookings.Contracts;
using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>
/// PUT /admin/championships/{id}/games/{gameId}/slot. The checks here give a quick answer; Bookings takes the hour or refuses it a
/// moment later, and until then the game keeps the old one.
/// </summary>
internal static class PlanGame
{
    private const int StepMinutes = 30;

    internal sealed record Request(Guid FieldId, DateTimeOffset StartsAt);

    internal sealed record Command(Guid AdminId, Guid Id, Guid GameId, Guid FieldId, DateTimeOffset StartsAt) : ICommand<AdminGameView>;

    internal sealed class Handler(
        ChampionshipsDbContext db, GameStore store, GameViews views, IFieldsQueries fields, IBookingsQueries bookings)
        : ICommandHandler<Command, AdminGameView>
    {
        public async Task<Result<AdminGameView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var championship = await db.Championships.AsNoTracking().SingleOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
            if (championship is null)
            {
                return ChampionshipsErrors.NotFound;
            }

            var game = await db.Games.AsNoTracking()
                .SingleOrDefaultAsync(g => g.Id == command.GameId && g.ChampionshipId == command.Id, cancellationToken);
            if (game is null)
            {
                return ChampionshipsErrors.GameNotFound;
            }

            var card = await fields.GetFieldCardAsync(command.FieldId, cancellationToken);
            if (card is null || card.Format != championship.Format || !championship.ComplexIds.Contains(card.ComplexId))
            {
                return ChampionshipsErrors.FieldNotSuitable;
            }

            var startsAt = command.StartsAt.ToUniversalTime();
            var slot = new GameSlot(command.FieldId, card.Name, card.ComplexName, startsAt, startsAt.AddMinutes(GameSlot.Minutes));
            // The time it has already needs no new check: by now it can even be in the past.
            if (!slot.IsSameAs(game.Pending ?? game.Slot) && await CheckAsync(game, slot, cancellationToken) is { } error)
            {
                return error;
            }

            var result = await store.ChangeAsync(
                command.Id,
                async (tournament, now) =>
                {
                    // The names are copied under the lock, where FieldDetailsConsumer also writes them: a new one cannot pass between the two.
                    var named = (await fields.GetFieldCardAsync(command.FieldId, cancellationToken))!;
                    return tournament.Plan(
                        tournament.Find(command.GameId)!, slot with { FieldName = named.Name, ComplexName = named.ComplexName }, command.AdminId, now);
                },
                cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminOneAsync(command.Id, command.GameId, cancellationToken);
        }

        private async Task<Error?> CheckAsync(Game game, GameSlot slot, CancellationToken cancellationToken)
        {
            if (slot.StartsAt.Ticks % TimeSpan.FromMinutes(StepMinutes).Ticks != 0)
            {
                return ChampionshipsErrors.InvalidStart;
            }

            var quote = await fields.GetSlotQuoteAsync(slot.FieldId, slot.StartsAt, slot.EndsAt, cancellationToken);
            if (quote.Status != SlotQuoteStatus.Available)
            {
                return quote.Status switch
                {
                    SlotQuoteStatus.FieldNotFound => ChampionshipsErrors.FieldNotSuitable,
                    SlotQuoteStatus.TooFarAhead => ChampionshipsErrors.TooFarAhead,
                    SlotQuoteStatus.InvalidPeriod => ChampionshipsErrors.InvalidStart,
                    _ => ChampionshipsErrors.OutsideOpeningHours,
                };
            }

            var busy = await bookings.GetBusyPeriodsAsync([slot.FieldId], slot.StartsAt, slot.EndsAt, cancellationToken);
            return busy.All(b => game.Slot is { } own && (b.FieldId, b.StartsAt, b.EndsAt) == (own.FieldId, own.StartsAt, own.EndsAt))
                ? null
                : ChampionshipsErrors.SlotTaken;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{ChampionshipRoutes.AdminGame}/slot", async (
                    Guid id,
                    Guid gameId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, AdminGameView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(
                        new Command(user.UserId, id, gameId, request.FieldId, request.StartsAt), cancellationToken);
                    return result.Match(
                        game => Results.Json(game, statusCode: game.PendingSlot is null ? StatusCodes.Status200OK : StatusCodes.Status202Accepted),
                        CustomResults.Problem);
                })
                .ForGameActions()
                .Produces<AdminGameView>(StatusCodes.Status202Accepted)
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
