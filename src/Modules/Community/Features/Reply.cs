using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Community.Data;
using Community.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Community.Features;

/// <summary>POST /forum/topics/{id}/replies (M-40). "Cavab" only quotes: the list stays flat.</summary>
internal static class Reply
{
    internal sealed record Request(
        [property: Description("New for every reply, the same for a repeat")] Guid RequestId,
        [property: Description("Plain text")] string Text,
        [property: Description("A message of this topic")] Guid? QuotedId);

    internal sealed record Command(Guid UserId, Guid TopicId, Guid RequestId, string Text, Guid? QuotedId) : ICommand<Response>
    {
        public byte[] Hash() => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { TopicId, Text, QuotedId }));
    }

    internal sealed record Response(bool Created, MessageView Message);

    internal sealed record Stored(Guid MessageId);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.Text).ValidText();
        }
    }

    internal sealed class Handler(CommunityDbContext db, ForumStore store, ForumViews views, IPlayersQueries players)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (!await players.HasProfileAsync(command.UserId, cancellationToken))
            {
                return CommunityErrors.ProfileNotFound;
            }

            var hash = command.Hash();
            var isNew = false;
            var written = await store.WriteAsync<Stored>(command.UserId, async now =>
            {
                if (await db.Requests.FindStoredAsync<Stored>(
                        command.UserId, command.RequestId, hash, CommunityErrors.RequestIdReused, cancellationToken) is { } repeated)
                {
                    return repeated;
                }

                if (await CheckAsync(command, now, cancellationToken) is { } error)
                {
                    return error;
                }

                var stored = new Stored(Guid.NewGuid());
                db.Messages.Add(new Message
                {
                    Id = stored.MessageId,
                    TopicId = command.TopicId,
                    AuthorId = command.UserId,
                    Text = command.Text,
                    QuotedId = command.QuotedId,
                    CreatedAt = now,
                });
                db.Requests.Store(command.UserId, command.RequestId, hash, StatusCodes.Status201Created, stored, now);
                isNew = true;
                return stored;
            }, cancellationToken);
            return written.IsFailure
                ? written.Error
                : new Response(isNew, await views.MessageAsync(written.Value.MessageId, command.UserId, cancellationToken));
        }

        private async Task<Error?> CheckAsync(Command command, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (await store.BannedUntilAsync(command.UserId, now, cancellationToken) is { } until)
            {
                return CommunityErrors.WritingBanned(until);
            }

            if (await store.KeepAsync(command.TopicId, cancellationToken) is not { IsFirst: true } first)
            {
                return CommunityErrors.TopicNotFound;
            }

            if (first.IsHidden)
            {
                return CommunityErrors.TopicHidden;
            }

            if (command.QuotedId is { } quotedId)
            {
                var quoted = await db.Messages.AsNoTracking()
                    .SingleOrDefaultAsync(m => m.Id == quotedId && m.TopicId == command.TopicId, cancellationToken);
                if (quoted is null)
                {
                    return CommunityErrors.MessageNotFound;
                }

                if (quoted.IsHidden)
                {
                    return CommunityErrors.MessageHidden;
                }
            }

            return await ForumStore.CheckDayAsync(
                db.Messages.Where(m => m.AuthorId == command.UserId && m.Id != m.TopicId).Select(m => m.CreatedAt),
                ForumRules.RepliesPerDay, now, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ForumRoutes.Topic}/replies", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.RequestId, ForumRules.CleanText(request.Text), request.QuotedId);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/{ForumRoutes.Topics}/{id}", r.Message) : Results.Ok(r.Message),
                        CustomResults.Problem);
                })
                .ForPlayers()
                .RequireRateLimiting(RateLimitPolicies.ForumPosts)
                .Produces<MessageView>()
                .Produces<MessageView>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
