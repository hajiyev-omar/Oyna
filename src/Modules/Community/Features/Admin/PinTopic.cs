using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Community.Data;
using Community.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Community.Features.Admin;

/// <summary>PUT and DELETE /admin/forum/topics/{id}/pin: "Sabitlənib" on M-39. No screen has it.</summary>
internal static class PinTopic
{
    internal sealed record Command(Guid AdminId, Guid TopicId, bool IsPinned) : ICommand;

    internal sealed class Handler(CommunityDbContext db, ForumStore store, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            // Rare: one lock for all sections, and two admins cannot pin a third and a fourth topic at once.
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext('forum:pins'))", cancellationToken);
            if (await db.Topics.SingleOrDefaultAsync(t => t.Id == command.TopicId, cancellationToken) is not { } topic)
            {
                return CommunityErrors.TopicNotFound;
            }

            if ((topic.PinnedAt is not null) == command.IsPinned)
            {
                return Result.Success();
            }

            var now = clock.GetUtcNow();
            if (command.IsPinned)
            {
                if (await db.Messages.AnyAsync(m => m.Id == topic.Id && m.HiddenAt != null, cancellationToken))
                {
                    return CommunityErrors.TopicHidden;
                }

                // Hidden ones too: they come back pinned.
                if (await db.Topics.CountAsync(t => t.Section == topic.Section && t.PinnedAt != null, cancellationToken) >= ForumRules.MaxPinned)
                {
                    return CommunityErrors.TooManyPinned;
                }
            }

            topic.PinnedAt = command.IsPinned ? now : null;
            store.Log(
                command.AdminId, command.IsPinned ? AdminActionType.TopicPinned : AdminActionType.TopicUnpinned, now, topic.Id, topic.AuthorId);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPut($"{ForumRoutes.AdminTopic}/pin", (Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                SendAsync(new Command(user.UserId, id, IsPinned: true), handler, cancellationToken)).ForAdminActions();
            app.MapDelete($"{ForumRoutes.AdminTopic}/pin", (Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                SendAsync(new Command(user.UserId, id, IsPinned: false), handler, cancellationToken)).ForAdminActions();
        }

        private static async Task<IResult> SendAsync(Command command, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
            (await handler.Handle(command, cancellationToken)).Match(() => Results.NoContent(), CustomResults.Problem);
    }
}
