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

/// <summary>
/// POST /admin/forum/messages/{id}/decide: the three buttons of A-14. Closes all open complaints of the message under the lock of its row,
/// so the second of two admins finds none.
/// </summary>
internal static class DecideComplaints
{
    internal enum Decision
    {
        Reject,
        Hide,
        HideAndBan,
    }

    internal sealed record Request([property: Description("Reject, Hide or HideAndBan (14 days, hides the message too)")] string Decision);

    internal sealed record Command(Guid AdminId, Guid MessageId, string Decision) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Decision).Must(d => ExactEnum.Parse<Decision>(d) is not null)
            .WithMessage($"The decision is one of: {string.Join(", ", Enum.GetNames<Decision>())}.");
    }

    internal sealed class Handler(CommunityDbContext db, ForumStore store) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            store.ModerateAsync(command.MessageId, command.AdminId, async (message, now) =>
            {
                var open = await db.Complaints.Where(c => c.MessageId == message.Id && c.Decision == null).ToListAsync(cancellationToken);
                if (open.Count == 0)
                {
                    return CommunityErrors.NothingToDecide;
                }

                if (open.Exists(c => c.PlayerId == command.AdminId))
                {
                    return CommunityErrors.OwnCase;
                }

                var decision = Enum.Parse<Decision>(command.Decision);
                var isHidden = decision != Decision.Reject;
                foreach (var complaint in open)
                {
                    complaint.Decide(isHidden ? ComplaintDecision.Hidden : ComplaintDecision.Rejected, now);
                }

                if (isHidden)
                {
                    message.HiddenAt = now;
                }

                var reasons = string.Join(", ", ReasonCount.Of(open.Select(c => c.Reason)).Select(r => $"{r.Reason} {r.Count}"));
                store.Log(
                    command.AdminId, isHidden ? AdminActionType.MessageHidden : AdminActionType.ComplaintsRejected, now, message.Id,
                    message.AuthorId, details: reasons);
                if (decision == Decision.HideAndBan)
                {
                    await BanAsync(message, command.AdminId, now, cancellationToken);
                }

                return Result.Success();
            }, cancellationToken);

        /// <summary>The message has an author: nobody can complain about an official one. Their lock is held.</summary>
        private async Task BanAsync(Message message, Guid adminId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var authorId = message.AuthorId!.Value;
            var ban = await db.WritingBans.SingleOrDefaultAsync(b => b.PlayerId == authorId, cancellationToken);
            if (ban is null)
            {
                ban = new WritingBan { PlayerId = authorId };
                db.WritingBans.Add(ban);
            }

            ban.Extend(now);
            store.Log(
                adminId, AdminActionType.WritingBanned, now, message.Id, authorId,
                details: string.Create(CultureInfo.InvariantCulture, $"until {ban.Until:u}"));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ForumRoutes.AdminMessage}/decide", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.Decision), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminActions();
    }
}
