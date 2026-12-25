using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Settings.Contracts;
using Settings.Data;
using Settings.Data.Configurations;
using Settings.Domain;
using SharedKernel;

namespace Settings.Features;

/// <summary>PUT /admin/settings: a new version based on the one the admin saw.</summary>
internal static class SaveSettings
{
    /// <summary>Nullable, so that a missing value is an error and not a zero.</summary>
    internal sealed record Request(
        int? Version,
        int? FreeCancellationHours,
        int? ActiveMatchLimit,
        int? HoldMinutes,
        int? MinLeadMinutes,
        int? EntryOpensMinutes,
        int? SecondCaptainHours,
        int? NoResultHours,
        int? AutoBlockNoShows);

    internal sealed record Command(
        Guid AdminId,
        int? Version,
        int? FreeCancellationHours,
        int? ActiveMatchLimit,
        int? HoldMinutes,
        int? MinLeadMinutes,
        int? EntryOpensMinutes,
        int? SecondCaptainHours,
        int? NoResultHours,
        int? AutoBlockNoShows) : ICommand<SettingsResponse>
    {
        /// <summary>Call only after validation.</summary>
        public PlatformSettings ToValues() => new(
            FreeCancellationHours!.Value,
            ActiveMatchLimit!.Value,
            HoldMinutes!.Value,
            MinLeadMinutes!.Value,
            EntryOpensMinutes!.Value,
            SecondCaptainHours!.Value,
            NoResultHours!.Value,
            AutoBlockNoShows!.Value);
    }

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Version).NotNull();
            InRange(RuleFor(c => c.FreeCancellationHours), SettingRules.FreeCancellationHours);
            InRange(RuleFor(c => c.ActiveMatchLimit), SettingRules.ActiveMatchLimit);
            InRange(RuleFor(c => c.HoldMinutes), SettingRules.HoldMinutes);
            InRange(RuleFor(c => c.MinLeadMinutes), SettingRules.MinLeadMinutes);
            RuleFor(c => c.MinLeadMinutes)
                .Must((c, lead) => lead is null || c.HoldMinutes is null || lead >= c.HoldMinutes + SettingRules.LeadAfterHold)
                .WithMessage($"The value is at least holdMinutes + {SettingRules.LeadAfterHold}.");
            InRange(RuleFor(c => c.EntryOpensMinutes), SettingRules.EntryOpensMinutes);
            InRange(RuleFor(c => c.SecondCaptainHours), SettingRules.SecondCaptainHours);
            InRange(RuleFor(c => c.NoResultHours), SettingRules.NoResultHours);
            InRange(RuleFor(c => c.AutoBlockNoShows), SettingRules.AutoBlockNoShows);
        }

        private static void InRange(IRuleBuilder<Command, int?> value, SettingRule rule) =>
            value.Must(v => v >= rule.Min && v <= rule.Max).WithMessage($"The value is {rule.Min} to {rule.Max}.");
    }

    internal sealed class Handler(SettingsDbContext db, TimeProvider clock) : ICommandHandler<Command, SettingsResponse>
    {
        public async Task<Result<SettingsResponse>> Handle(Command command, CancellationToken cancellationToken)
        {
            var current = await db.CurrentAsync(cancellationToken);
            if (current.Version != command.Version)
            {
                return SettingsErrors.VersionConflict;
            }

            var values = command.ToValues();
            if (values == current.ToValues())
            {
                return SettingsResponse.From(current);
            }

            var next = current.Next(values, command.AdminId, clock.GetUtcNow());
            db.Versions.Add(next);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(SettingsVersionConfiguration.PrimaryKey))
            {
                return SettingsErrors.VersionConflict;
            }

            return SettingsResponse.From(next);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(SettingsRoutes.Settings, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, SettingsResponse> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId,
                        request.Version,
                        request.FreeCancellationHours,
                        request.ActiveMatchLimit,
                        request.HoldMinutes,
                        request.MinLeadMinutes,
                        request.EntryOpensMinutes,
                        request.SecondCaptainHours,
                        request.NoResultHours,
                        request.AutoBlockNoShows);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<SettingsResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
