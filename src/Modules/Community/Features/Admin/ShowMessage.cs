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
using SharedKernel;

namespace Community.Features.Admin;

/// <summary>
/// POST /admin/forum/messages/{id}/show: undoes "Gizlət", for a topic too. No screen has it. Hiding deleted nothing, so the likes, the
/// replies, the pin and the place among the popular topics are back at once. The complaints stay decided, and a ban stays.
/// </summary>
internal static class ShowMessage
{
    internal sealed record Request([property: Description("Only for the log")] string Reason);

    internal sealed record Command(Guid AdminId, Guid MessageId, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Reason).ValidReason();
    }

    internal sealed class Handler(ForumStore store) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            store.ModerateAsync(command.MessageId, command.AdminId, (message, now) =>
            {
                if (message.HiddenAt is not { } hiddenAt)
                {
                    return Task.FromResult<Result>(CommunityErrors.NotHidden);
                }

                message.HiddenAt = null;
                store.Log(
                    command.AdminId, AdminActionType.MessageShown, now, message.Id, message.AuthorId, command.Reason,
                    string.Create(CultureInfo.InvariantCulture, $"hidden since {hiddenAt:u}"));
                return Task.FromResult(Result.Success());
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ForumRoutes.AdminMessage}/show", async (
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
