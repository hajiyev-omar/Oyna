using System.Globalization;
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

/// <summary>
/// POST /scanner/offline-entries (S-01b): entries that were decided on the phone without internet. Every one is judged for the
/// moment it was made and saved on its own, so the phone can repeat the whole call until all are answered.
/// </summary>
internal static class SendOfflineEntries
{
    private const int MaxEntries = 200;

    /// <summary>A phone that found internet the next day.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    /// <summary>The phone counts the time of the server from its own clock.</summary>
    private static readonly TimeSpan ClockError = TimeSpan.FromMinutes(1);

    internal sealed record Request(Guid ComplexId, IReadOnlyList<RequestEntry>? Entries);

    internal sealed record RequestEntry(
        Guid RequestId, Guid MatchId, Guid PlayerId, DateTimeOffset EnteredAt, string? Code = null, string? Reason = null, string? Comment = null);

    internal sealed record Command(Guid UserId, Guid ComplexId, IReadOnlyList<Entry> Entries) : ICommand<Response>;

    /// <param name="Code">By QR; otherwise by hand, with a reason.</param>
    internal sealed record Entry(
        Guid RequestId, Guid MatchId, Guid PlayerId, DateTimeOffset At, string? Code, ManualReason? Reason, string? Comment);

    internal sealed record Response(IReadOnlyList<Answer> Results);

    /// <param name="Code">Only for Refused.</param>
    internal sealed record Answer(Guid RequestId, string Result, string? Code);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.ComplexId).NotEmpty();
            RuleFor(c => c.Entries).Must(e => e.Count is >= 1 and <= MaxEntries).WithMessage($"Send 1 to {MaxEntries} entries.");
            RuleFor(c => c.Entries)
                .Must(entries => entries.All(e => e.RequestId != Guid.Empty && e.MatchId != Guid.Empty && e.PlayerId != Guid.Empty))
                .WithMessage("Every entry needs requestId, matchId and playerId.");
            RuleFor(c => c.Entries)
                .Must(entries => entries.All(e => e.Code is null ? e.Reason is not null : e.Reason is null && TicketCodes.IsCode(e.Code)))
                .WithMessage("Every entry has 8 digits of a code or a known reason, not both.");
            RuleForEach(c => c.Entries).ChildRules(e => e.RuleFor(x => x.Comment).ValidComment(x => x.Reason)).OverridePropertyName("Comment");
        }
    }

    internal sealed class Handler(
        AccessDbContext db, StaffGate staff, Gate gate, IMatchesQueries matches, IFieldsQueries fields, TicketCodes codes, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var member = await staff.RequireAsync(command.UserId, command.ComplexId, cancellationToken);
            if (member.IsFailure)
            {
                return member.Error;
            }

            var answers = new List<Answer>();
            foreach (var entry in command.Entries)
            {
                db.ChangeTracker.Clear();
                var saved = await SaveAsync(command, entry, member.Value.Id, cancellationToken);
                answers.Add(saved.IsSuccess
                    ? new Answer(entry.RequestId, saved.Value, Code: null)
                    : new Answer(entry.RequestId, "Refused", saved.Error.Code));
            }

            return new Response(answers);
        }

        private async Task<Result<string>> SaveAsync(
            Command command, Entry entry, Guid staffId, CancellationToken cancellationToken)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"offline|{entry.MatchId}|{entry.PlayerId}|{entry.At.UtcTicks}|{entry.Code}|{entry.Reason}|{entry.Comment}")));
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.LockPlayerAsync(entry.PlayerId, cancellationToken);
            if (await db.Requests.FindStoredAsync<string>(
                    command.UserId, entry.RequestId, hash, AccessErrors.RequestIdReused, cancellationToken) is { } stored)
            {
                return stored;
            }

            var match = await matches.GetRosterAsync(entry.MatchId, cancellationToken);
            if (match is null)
            {
                return AccessErrors.MatchNotFound;
            }

            if ((await fields.GetFieldCardAsync(match.FieldId, cancellationToken))!.ComplexId != command.ComplexId)
            {
                return AccessErrors.WrongComplex;
            }

            var now = clock.GetUtcNow();
            if (await RefusalAsync(command.UserId, entry, match, now, cancellationToken) is { } refused)
            {
                return refused;
            }

            var isRepeat = await gate.EntryOfAsync(match.BookingId, entry.PlayerId, cancellationToken) is not null;
            var checkIn = entry.Reason is { } reason
                ? CheckIn.ByHand(match, command.ComplexId, entry.PlayerId, staffId, reason, entry.Comment, isRepeat, entry.At, isOffline: true)
                : CheckIn.Scan((await TicketAsync(entry, cancellationToken))!, staffId, isRepeat, entry.At, isOffline: true);
            checkIn.Confirm(staffId, entry.At);
            db.CheckIns.Add(checkIn);
            await db.NoShows
                .Where(n => n.MatchId == entry.MatchId && n.PlayerId == entry.PlayerId && n.VoidedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.VoidedAt, now), cancellationToken);
            var answer = isRepeat ? "EnteredAgain" : "Entered";
            db.Requests.Store(command.UserId, entry.RequestId, hash, StatusCodes.Status200OK, answer, now);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(IdempotentRequest.KeyConstraint))
            {
                return AccessErrors.RequestIdReused;   // at the same moment, for another player
            }

            await transaction.CommitAsync(cancellationToken);
            return answer;
        }

        /// <summary>The questions of the gate, asked for the moment of the entry and not for now.</summary>
        private async Task<Error?> RefusalAsync(
            Guid userId, Entry entry, MatchRoster match, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (entry.At > now + ClockError)
            {
                return AccessErrors.InvalidTime;
            }

            if (entry.At < now - MaxAge)
            {
                return AccessErrors.TooOld;
            }

            var tickets = await db.Tickets.AsNoTracking()
                .Where(t => t.MatchId == entry.MatchId && t.PlayerId == entry.PlayerId)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync(cancellationToken);
            var hasSeat = match.Seats.Any(s => s.PlayerId == entry.PlayerId);
            if (tickets.Count == 0)
            {
                return hasSeat ? AccessErrors.NotReady : AccessErrors.PlayerNotInMatch;
            }

            // A player who left after the entry was in all the same. Nobody knows when, until the event says it.
            var held = tickets.Find(t => t.RevokedAt is null || t.RevokedAt > entry.At);
            if (held is null)
            {
                return AccessErrors.Revoked(tickets[0].RevokeReason!.Value);
            }

            if (held.RevokedAt is null && !hasSeat)
            {
                return AccessErrors.NotReady;
            }

            if (Gate.CheckTime(match.StartsAt, match.EntryOpensAt, match.EndsAt, entry.At) is { } wrongTime)
            {
                return wrongTime;
            }

            if (entry.PlayerId == userId)
            {
                return AccessErrors.OwnEntry;
            }

            return entry.Code is null
                ? (await gate.PlayerAsync(entry.PlayerId, cancellationToken)).HasPhoto ? null : AccessErrors.PhotoMissing
                : tickets.Any(t => IsOf(t, entry)) ? null : AccessErrors.CodeExpired;
        }

        private async Task<Ticket?> TicketAsync(Entry entry, CancellationToken cancellationToken) =>
            (await db.Tickets.AsNoTracking()
                .Where(t => t.MatchId == entry.MatchId && t.PlayerId == entry.PlayerId)
                .ToListAsync(cancellationToken)).Find(t => IsOf(t, entry));

        private bool IsOf(Ticket ticket, Entry entry) =>
            ticket.KeyId is { } keyId
            && (ticket.RevokedAt is null || ticket.RevokedAt > entry.At)
            && codes.IsRight(ticket.Id, keyId, entry.Code!, entry.At);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(ScannerRoutes.OfflineEntries, async (
                    Request request, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var entries = (request.Entries ?? []).Select(e => new Entry(
                        e.RequestId, e.MatchId, e.PlayerId, e.EnteredAt.ToUniversalTime(), e.Code,
                        ExactEnum.Parse<ManualReason>(e.Reason), CommentRules.Clean(e.Comment)));
                    var result = await handler.Handle(new Command(user.UserId, request.ComplexId, [.. entries]), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForScanner()
                .RequireRateLimiting(RateLimitPolicies.Scans)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}
