using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using Access.Contracts;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Community.Data;
using Community.Domain;
using Fields.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Community.Features;

/// <summary>POST /forum/topics: screen M-41. A review needs an entry by QR in a match that is over, on any field of the complex.</summary>
internal static class CreateTopic
{
    internal sealed record Request(
        [property: Description("New for every form, the same for a repeat")] Guid RequestId,
        [property: Description("Reviews, Search, Tactics or About")] string Section,
        [property: Description("Only for Reviews, and required there")] Guid? ComplexId,
        string Title,
        [property: Description("Plain text")] string Text);

    internal sealed record Command(Guid UserId, Guid RequestId, string Section, Guid? ComplexId, string Title, string Text)
        : ICommand<Response>
    {
        public byte[] Hash() => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Section, ComplexId, Title, Text }));
    }

    internal sealed record Response(bool Created, TopicView Topic);

    internal sealed record Stored(Guid TopicId);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.Section).Must(s => ExactEnum.Parse<ForumSection>(s) is not null)
                .WithMessage($"The section is one of: {string.Join(", ", Enum.GetNames<ForumSection>())}.");
            RuleFor(c => c.ComplexId).Must((c, id) => (c.Section == nameof(ForumSection.Reviews)) == id is not null)
                .WithMessage("Reviews need a complex, the other sections have none.");
            RuleFor(c => c.Title).Must(t => ForumRules.IsText(t, ForumRules.MinTitle, ForumRules.MaxTitle))
                .WithMessage($"The title must be {ForumRules.MinTitle} to {ForumRules.MaxTitle} characters.");
            RuleFor(c => c.Text).ValidText();
        }
    }

    internal sealed class Handler(
        CommunityDbContext db,
        ForumStore store,
        ForumViews views,
        IPlayersQueries players,
        IFieldsQueries fields,
        IAccessQueries access,
        TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var hash = command.Hash();
            if (await FindStoredAsync(command, hash, cancellationToken) is { } repeated)
            {
                return repeated.IsFailure ? repeated.Error : await AnswerAsync(created: false, repeated.Value, command, cancellationToken);
            }

            if (!await players.HasProfileAsync(command.UserId, cancellationToken))
            {
                return CommunityErrors.ProfileNotFound;
            }

            // Before the lock: a match that was played stays played.
            var complex = await ReviewedAsync(command, cancellationToken);
            if (complex.IsFailure)
            {
                return complex.Error;
            }

            var isNew = false;
            var written = await store.WriteAsync<Stored>(command.UserId, async now =>
            {
                if (await FindStoredAsync(command, hash, cancellationToken) is { } parallel)
                {
                    return parallel;
                }

                if (await store.BannedUntilAsync(command.UserId, now, cancellationToken) is { } until)
                {
                    return CommunityErrors.WritingBanned(until);
                }

                if (await ForumStore.CheckDayAsync(
                        db.Topics.Where(t => t.AuthorId == command.UserId).Select(t => t.CreatedAt), ForumRules.TopicsPerDay, now,
                        cancellationToken) is { } limit)
                {
                    return limit;
                }

                var stored = new Stored(Add(command, complex.Value, now));
                db.Requests.Store(command.UserId, command.RequestId, hash, StatusCodes.Status201Created, stored, now);
                isNew = true;
                return stored;
            }, cancellationToken);
            return written.IsFailure ? written.Error : await AnswerAsync(isNew, written.Value, command, cancellationToken);
        }

        /// <summary>The complex of a review, null for the other sections.</summary>
        private async Task<Result<ComplexCard?>> ReviewedAsync(Command command, CancellationToken cancellationToken)
        {
            if (command.ComplexId is not { } id)
            {
                return Result.Success<ComplexCard?>(null);
            }

            var now = clock.GetUtcNow();
            if ((await fields.GetVisibleComplexesAsync(now, cancellationToken)).FirstOrDefault(c => c.Id == id) is not { } complex)
            {
                return CommunityErrors.ComplexNotFound;
            }

            return (await access.GetPlayedComplexesAsync(command.UserId, now, cancellationToken)).Contains(id)
                ? complex
                : CommunityErrors.NotPlayedThere;
        }

        private Guid Add(Command command, ComplexCard? complex, DateTimeOffset now)
        {
            var id = Guid.NewGuid();
            db.Topics.Add(new Topic
            {
                Id = id,
                Section = Enum.Parse<ForumSection>(command.Section),
                Title = command.Title,
                AuthorId = command.UserId,
                ComplexId = complex?.Id,
                ComplexName = complex?.Name,
                CreatedAt = now,
            });
            db.Messages.Add(new Message { Id = id, TopicId = id, AuthorId = command.UserId, Text = command.Text, CreatedAt = now });
            return id;
        }

        private Task<Result<Stored>?> FindStoredAsync(Command command, byte[] hash, CancellationToken cancellationToken) =>
            db.Requests.FindStoredAsync<Stored>(
                command.UserId, command.RequestId, hash, CommunityErrors.RequestIdReused, cancellationToken);

        private async Task<Result<Response>> AnswerAsync(bool created, Stored stored, Command command, CancellationToken cancellationToken)
        {
            var topic = await views.TopicAsync(
                stored.TopicId, command.UserId, cursor: null, ForumChecks.DefaultPageSize, cancellationToken);
            return topic.IsFailure ? topic.Error : new Response(created, topic.Value);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(ForumRoutes.Topics, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, request.RequestId, request.Section, request.ComplexId, ForumRules.CleanTitle(request.Title),
                        ForumRules.CleanText(request.Text));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.Created ? Results.Created($"/api/v1/{ForumRoutes.Topics}/{r.Topic.Id}", r.Topic) : Results.Ok(r.Topic),
                        CustomResults.Problem);
                })
                .ForPlayers()
                .RequireRateLimiting(RateLimitPolicies.ForumPosts)
                .Produces<TopicView>()
                .Produces<TopicView>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
