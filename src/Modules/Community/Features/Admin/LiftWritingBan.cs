using System.ComponentModel;
using System.Globalization;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Community.Data;
using Community.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Community.Features.Admin;

/// <summary>POST /admin/forum/players/{id}/lift-writing-ban: ends a ban early. No screen has it. Hidden messages stay hidden.</summary>
internal static class LiftWritingBan
{
    internal sealed record Request([property: Description("Only for the log")] string Reason);

    internal sealed record Command(Guid AdminId, Guid PlayerId, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Reason).ValidReason();
    }

    internal sealed class Handler(CommunityDbContext db, ForumStore store) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (command.PlayerId == command.AdminId)
            {
                return CommunityErrors.OwnCase;
            }

            // Under the lock of the player, as the ban itself.
            return await store.WriteAsync<WritingBan>(command.PlayerId, async now =>
            {
                var ban = await db.WritingBans.SingleOrDefaultAsync(b => b.PlayerId == command.PlayerId && b.Until > now, cancellationToken);
                if (ban is null)
                {
                    return CommunityErrors.NotBanned;
                }

                db.WritingBans.Remove(ban);
                store.Log(
                    command.AdminId, AdminActionType.WritingBanLifted, now, messageId: null, command.PlayerId, command.Reason,
                    string.Create(CultureInfo.InvariantCulture, $"until {ban.Until:u}"));
                return ban;
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ForumRoutes.AdminPlayer}/lift-writing-ban", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, ReasonRules.Clean(request.Reason)), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminActions();
    }
}
