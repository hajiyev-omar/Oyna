using System.Security.Cryptography;
using System.Text;
using Access.Data;
using Access.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Fields.Contracts;
using FluentValidation;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Access.Features.Scanner;

/// <summary>POST /scanner/manual-entries (S-04b): in without a code, only with a place in the match, and with a reason.</summary>
internal static class EnterByHand
{
    internal sealed record Request(Guid RequestId, Guid MatchId, Guid PlayerId, string? Reason, string? Comment = null);

    internal sealed record Command(
        Guid UserId, Guid RequestId, Guid MatchId, Guid PlayerId, ManualReason? Reason, string? Comment) : ICommand<Response>;

    internal sealed record Response(bool IsNew, EntryDto Entry);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.RequestId).NotEmpty();
            RuleFor(c => c.MatchId).NotEmpty();
            RuleFor(c => c.PlayerId).NotEmpty();
            RuleFor(c => c.Reason).NotNull().WithMessage($"The reason is one of: {string.Join(", ", Enum.GetNames<ManualReason>())}.");
            RuleFor(c => c.Comment).ValidComment(c => c.Reason);
        }
    }

    internal sealed class Handler(
        AccessDbContext db, StaffGate staff, Gate gate, IMatchesQueries matches, IFieldsQueries fields, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (await matches.GetRosterAsync(command.MatchId, cancellationToken) is not { } known)
            {
                return AccessErrors.MatchNotFound;
            }

            var complexId = (await fields.GetFieldCardAsync(known.FieldId, cancellationToken))!.ComplexId;
            var member = await staff.RequireAsync(command.UserId, complexId, cancellationToken);
            if (member.IsFailure)
            {
                return member.Error;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
                $"manual|{command.MatchId}|{command.PlayerId}|{command.Reason}|{command.Comment}"));
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockPlayerAsync(command.PlayerId, cancellationToken);
            if (await db.Requests.FindStoredAsync<EntryDto>(
                    command.UserId, command.RequestId, hash, AccessErrors.RequestIdReused, cancellationToken) is { } stored)
            {
                return stored.IsSuccess ? new Response(IsNew: false, stored.Value) : stored.Error;
            }

            var now = clock.GetUtcNow();
            var seat = await gate.RequireSeatAsync(command.MatchId, command.PlayerId, cancellationToken);
            if (seat.IsFailure && seat.Error.Type == ErrorType.NotFound)
            {
                return seat.Error;
            }

            if ((seat.IsFailure ? seat.Error : Gate.CheckTime(known.StartsAt, known.EntryOpensAt, known.EndsAt, now)) is { } refused)
            {
                return await gate.AboutAsync(refused, command.PlayerId, cancellationToken);
            }

            if (!(await gate.PlayerAsync(command.PlayerId, cancellationToken)).HasPhoto)
            {
                return await gate.AboutAsync(AccessErrors.PhotoMissing, command.PlayerId, cancellationToken);
            }

            if (command.PlayerId == command.UserId)
            {
                return AccessErrors.OwnEntry;
            }

            var entry = await gate.EntryOfAsync(known.BookingId, command.PlayerId, cancellationToken);
            var checkIn = CheckIn.ByHand(
                known, complexId, command.PlayerId, member.Value.Id, command.Reason!.Value, command.Comment, isRepeat: entry is not null, now);
            db.CheckIns.Add(checkIn);
            var answer = new EntryDto(checkIn.Id, now);
            if (entry is null)
            {
                checkIn.Confirm(member.Value.Id, now);
                db.Requests.Store(command.UserId, command.RequestId, hash, StatusCodes.Status201Created, answer, now);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                return AccessErrors.RequestIdReused;   // at the same moment, for another player
            }

            await transaction.CommitAsync(cancellationToken);
            return entry is null
                ? new Response(IsNew: true, answer)
                : await gate.UsedAsync(entry, checkIn, known, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(ScannerRoutes.ManualEntries, async (
                    Request request, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, request.RequestId, request.MatchId, request.PlayerId,
                        ExactEnum.Parse<ManualReason>(request.Reason), CommentRules.Clean(request.Comment));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.IsNew ? Results.Json(r.Entry, statusCode: StatusCodes.Status201Created) : Results.Ok(r.Entry),
                        CustomResults.Problem);
                })
                .ForScanner()
                .RequireRateLimiting(RateLimitPolicies.Scans)
                .Produces<EntryDto>()
                .Produces<EntryDto>(StatusCodes.Status201Created)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}

internal static class CommentRules
{
    /// <summary>"Other" says nothing by itself, so it needs words.</summary>
    public static IRuleBuilderOptions<T, string?> ValidComment<T>(this IRuleBuilder<T, string?> rule, Func<T, ManualReason?> reasonOf) =>
        rule.Must((item, comment) =>
                (comment?.Length ?? 0) <= CheckIn.MaxComment
                && (reasonOf(item) != ManualReason.Other || comment?.Length >= CheckIn.MinComment))
            .WithMessage($"Other needs a comment of {CheckIn.MinComment} to {CheckIn.MaxComment} characters.");

    public static string? Clean(string? comment) => string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
}
