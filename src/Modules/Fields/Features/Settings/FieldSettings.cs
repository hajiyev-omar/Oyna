using System.ComponentModel;
using Bookings.Contracts;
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

namespace Fields.Features.Settings;

/// <summary>The body of O-09.</summary>
internal sealed record FieldSettingsResponse(
    Guid Id,
    Guid ComplexId,
    string ComplexName,
    int Version,
    string Name,
    [property: Description("5x5, 6x6, 7x7, 8x8 or 11x11")] string Format,
    [property: Description("ArtificialGrass, NaturalGrass, Parquet or Rubber")] string Surface,
    bool Indoor,
    int? LengthMeters,
    int? WidthMeters,
    bool IsActive,
    [property: Description("False while players have booked: format and indoor stay")] bool CanChangeFormat,
    bool HasPrices,
    long? PriceFromMinor,
    long? PriceToMinor,
    int MinBookingMinutes,
    int SlotStepMinutes);

/// <summary>What the owner fills in on O-09, for a new field and for an old one.</summary>
internal sealed class FieldLookValidator : AbstractValidator<FieldLook>
{
    public FieldLookValidator()
    {
        RuleFor(f => f.Name).Must(n => SaveComplexSettings.Validator.IsText(n, 60)).WithMessage("1 to 60 characters.");
        RuleFor(f => f.Format).Must(FieldValues.Formats.Contains).WithMessage($"The format is one of: {string.Join(", ", FieldValues.Formats)}.");
        RuleFor(f => f.Surface).Must(FieldValues.Surfaces.Contains)
            .WithMessage($"The surface is one of: {string.Join(", ", FieldValues.Surfaces)}.");
        RuleFor(f => f.LengthMeters).InclusiveBetween(10, 150);
        RuleFor(f => f.WidthMeters).InclusiveBetween(10, 150);
    }
}

internal sealed class FieldSettingsView(FieldsDbContext db, IBookingsQueries bookings)
{
    /// <summary>Null for a field of somebody else, as if it did not exist.</summary>
    public async Task<FieldSettingsResponse?> LoadAsync(Guid fieldId, Guid ownerId, CancellationToken cancellationToken)
    {
        var complex = await db.Complexes.AsNoTracking()
            .Include(c => c.Hours).Include(c => c.Fields.Where(f => f.Id == fieldId)).ThenInclude(f => f.Prices)
            .AsSplitQuery()
            .SingleOrDefaultAsync(c => c.OwnerId == ownerId && c.Fields.Any(f => f.Id == fieldId), cancellationToken);
        if (complex is null)
        {
            return null;
        }

        var field = complex.Fields.Single();
        var prices = PriceGrid.InHours(complex.Hours, field.Prices).Select(p => (long?)p.PricePerHourMinor).ToList();
        return new FieldSettingsResponse(
            field.Id,
            complex.Id,
            complex.Name,
            field.Version,
            field.Name,
            field.Format,
            field.Surface,
            field.Indoor,
            field.LengthMeters,
            field.WidthMeters,
            field.IsActive,
            !await HasPlayersAsync(field.Id, cancellationToken),
            prices.Count > 0,
            prices.Min(),
            prices.Max(),
            SlotPricing.MinBookingMinutes,
            LocalHours.Step);
    }

    /// <summary>Whether players have chosen the field for a match or a game to come. Final under the lock of the field.</summary>
    public async Task<bool> HasPlayersAsync(Guid fieldId, CancellationToken cancellationToken) =>
        (await bookings.GetComingAsync([fieldId], cancellationToken)).Any(b => b.Kind != "Own");
}

/// <summary>GET /owner/fields/{fieldId}: the form of O-09.</summary>
internal static class GetFieldSettings
{
    internal sealed record Query(Guid OwnerId, Guid FieldId) : IQuery<FieldSettingsResponse>;

    internal sealed class Handler(FieldSettingsView view) : IQueryHandler<Query, FieldSettingsResponse>
    {
        public async Task<Result<FieldSettingsResponse>> Handle(Query query, CancellationToken cancellationToken) =>
            await view.LoadAsync(query.FieldId, query.OwnerId, cancellationToken) is { } field ? field : FieldsErrors.FieldNotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(SettingsRoutes.OneField, async (
                    Guid fieldId, IUserContext user, IQueryHandler<Query, FieldSettingsResponse> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, fieldId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSettings()
                .Produces<FieldSettingsResponse>();
    }
}
