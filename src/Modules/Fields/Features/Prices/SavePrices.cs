using System.Text.Json;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features.Prices;

/// <summary>
/// PUT /owner/complexes/{complexId}/prices: whole grids of one or several fields, all or none. Bookings have copied their price and keep it.
/// </summary>
internal static class SavePrices
{
    internal sealed record Request(IReadOnlyList<FieldGrid>? Fields);

    internal sealed record FieldGrid(Guid FieldId, int Version, IReadOnlyList<CellDto>? Cells);

    internal sealed record Command(Guid OwnerId, Guid ComplexId, IReadOnlyList<FieldGrid> Fields) : ICommand<PricesResponse>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Fields).NotEmpty().Must(f => f.Count <= 100 && f.Select(x => x.FieldId).Distinct().Count() == f.Count)
                .WithMessage("Every field once.");
            RuleForEach(c => c.Fields).ChildRules(f => f.RuleFor(x => x.Cells)
                .Must(c => c is { Count: <= PriceGrid.MaxCells } && c.All(cell => cell is not null))
                .WithMessage($"At most {PriceGrid.MaxCells} cells."));
        }
    }

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : ICommandHandler<Command, PricesResponse>
    {
        public async Task<Result<PricesResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await ComplexLock.ByIdAsync(db, command.ComplexId, cancellationToken);
            if (await db.FindOwnAsync(command.ComplexId, command.OwnerId, cancellationToken) is not { } complex)
            {
                return FieldsErrors.ComplexNotFound;
            }

            foreach (var grid in command.Fields)
            {
                if (complex.Fields.SingleOrDefault(f => f.Id == grid.FieldId) is not { } field)
                {
                    return FieldsErrors.FieldNotFound;
                }

                if (CellDto.Parse(complex.Hours, grid.Cells!) is not { } cells)
                {
                    return FieldsErrors.PricesInvalid;
                }

                var prices = PriceGrid.ToPrices(field.Id, cells);
                if (prices.Count == 0)
                {
                    return FieldsErrors.NoPrices;
                }

                if (PriceGrid.AreSame(field.Prices, prices))
                {
                    continue;   // also a repeat of a request whose answer was lost
                }

                if (field.PricesVersion != grid.Version)
                {
                    return FieldsErrors.PricesChanged;
                }

                await ReplaceAsync(field, prices, command.OwnerId, cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return PricesResponse.Of((await db.FindOwnAsync(command.ComplexId, command.OwnerId, cancellationToken))!);
        }

        private async Task ReplaceAsync(Field field, IReadOnlyList<HourPrice> prices, Guid ownerId, CancellationToken cancellationToken)
        {
            await db.HourPrices.Where(p => p.FieldId == field.Id).ExecuteDeleteAsync(cancellationToken);
            await db.Fields.Where(f => f.Id == field.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(f => f.PricesVersion, f => f.PricesVersion + 1), cancellationToken);
            db.HourPrices.AddRange(prices);
            db.PriceChanges.Add(new PriceChange
            {
                Id = Guid.NewGuid(),
                FieldId = field.Id,
                ChangedBy = ownerId,
                At = clock.GetUtcNow(),
                Before = ToJson(field.Prices),
                After = ToJson(prices),
            });
        }

        private static string ToJson(IEnumerable<HourPrice> prices) => JsonSerializer.Serialize(
            prices.Select(p => CellDto.Of(new PriceCell(p.Day, p.FromMinute, p.ToMinute, p.PricePerHourMinor))), JsonSerializerOptions.Web);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(PriceRoutes.Prices, async (
                    Guid complexId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, PricesResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, complexId, request.Fields ?? []), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwners()
                .Produces<PricesResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
