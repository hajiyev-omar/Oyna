using System.ComponentModel;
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
using Players.Contracts;
using SharedKernel;

namespace Community.Features;

/// <summary>POST /forum/messages/{id}/complaints: the flag on M-40. Also with a writing ban: an insult can still be reported.</summary>
internal static class Complain
{
    internal sealed record Request(
        [property: Description("Insult, Advertising, FalseReview or Other")] string Reason,
        [property: Description("Required for Other")] string? Comment);

    internal sealed record Command(Guid UserId, Guid MessageId, string Reason, string? Comment) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Reason).Must(r => ExactEnum.Parse<ComplaintReason>(r) is not null)
                .WithMessage($"The reason is one of: {string.Join(", ", Enum.GetNames<ComplaintReason>())}.");
            RuleFor(c => c.Comment)
                .Must((c, comment) => comment is null
                    ? c.Reason != nameof(ComplaintReason.Other)
                    : ForumRules.IsText(comment, ForumRules.MinComment, ForumRules.MaxComment))
                .WithMessage($"The comment must be {ForumRules.MinComment} to {ForumRules.MaxComment} characters, Other needs one.");
        }
    }

    internal sealed class Handler(CommunityDbContext db, ForumStore store, IPlayersQueries players) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (!await players.HasProfileAsync(command.UserId, cancellationToken))
            {
                return CommunityErrors.ProfileNotFound;
            }

            return await store.WriteAsync<Complaint>(command.UserId, async now =>
            {
                var reason = Enum.Parse<ComplaintReason>(command.Reason);
                if (await db.Complaints.AsNoTracking().SingleOrDefaultAsync(
                        c => c.MessageId == command.MessageId && c.PlayerId == command.UserId, cancellationToken) is { } earlier)
                {
                    return earlier.Reason == reason && earlier.Comment == command.Comment ? earlier : CommunityErrors.AlreadyComplained;
                }

                if (await store.KeepAsync(command.MessageId, cancellationToken) is not { } message)
                {
                    return CommunityErrors.MessageNotFound;
                }

                if (message.IsHidden)
                {
                    return CommunityErrors.MessageHidden;
                }

                if (message.AuthorId is null)
                {
                    return CommunityErrors.OfficialMessage;
                }

                if (message.AuthorId == command.UserId)
                {
                    return CommunityErrors.OwnMessage;
                }

                if (await ForumStore.CheckDayAsync(
                        db.Complaints.Where(c => c.PlayerId == command.UserId).Select(c => c.At), ForumRules.ComplaintsPerDay, now,
                        cancellationToken) is { } limit)
                {
                    return limit;
                }

                var complaint = new Complaint
                {
                    MessageId = message.Id, PlayerId = command.UserId, Reason = reason, Comment = command.Comment, At = now,
                };
                db.Complaints.Add(complaint);
                return complaint;
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ForumRoutes.Message}/complaints", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var comment = ForumRules.CleanText(request.Comment);
                    var command = new Command(user.UserId, id, request.Reason, comment.Length == 0 ? null : comment);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForPlayers()
                .RequireRateLimiting(RateLimitPolicies.ForumPosts)
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
