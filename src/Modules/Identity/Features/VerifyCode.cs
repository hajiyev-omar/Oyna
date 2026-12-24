using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Identity.Data;
using Identity.Domain;
using Identity.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharedKernel;

namespace Identity.Features;

/// <summary>POST /auth/otp/verify: checks the code, creates the account on first sign-in, starts a session.</summary>
internal static class VerifyCode
{
    internal const string Web = "web";
    internal const string Mobile = "mobile";

    /// <summary>Annotations only describe the fields in the OpenAPI document; the Validator below enforces them.</summary>
    internal sealed record Request(
        [property: RegularExpression(Domain.Phone.Pattern), Description("+994 and 9 digits")] string Phone,
        [property: RegularExpression("^[0-9]{6}$"), Description("The 6-digit code from the SMS")] string Code,
        [property: AllowedValues(Mobile, Web), Description("web: refresh token in a cookie; mobile: in the body")] string Client);

    internal sealed record Command(string Phone, string Code, string Client) : ICommand<SignedIn>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Phone).Must(Phone.IsValid).WithMessage("The phone must be +994 followed by 9 digits.");
            RuleFor(c => c.Code).Matches("^[0-9]{6}$").WithMessage("The code is 6 digits.");
            RuleFor(c => c.Client).Must(c => c is Web or Mobile).WithMessage("The client is 'web' or 'mobile'.");
        }
    }

    internal sealed class Handler(
        IdentityDbContext db,
        Secrets secrets,
        SessionIssuer sessions,
        TimeProvider clock,
        IOptions<IdentityOptions> options) : ICommandHandler<Command, SignedIn>
    {
        private readonly IdentityOptions _settings = options.Value;

        public async Task<Result<SignedIn>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await OtpLedger.LockAsync(db, command.Phone, cancellationToken);
            var now = clock.GetUtcNow();

            // 1. The number's hourly budget of wrong guesses, across all its codes.
            var window = await OtpLedger.LastHourAsync(db, command.Phone, now, cancellationToken);
            var phoneLeft = _settings.FailedVerifiesPerPhonePerHour - window.Failures;
            if (phoneLeft <= 0)
            {
                return IdentityErrors.TooManyAttempts.WithRetryAfter(OtpLedger.UntilWindowFrees(window, now));
            }

            // 2. The open code. Expired, used, replaced and never-sent look the same to the client.
            var code = await db.OtpCodes.AsNoTracking()
                .Where(c => c.Phone == command.Phone && c.ClosedAt == null)
                .Select(c => new { c.Id, c.CodeHash, c.Attempts, c.ExpiresAt, c.CreatedAt })
                .SingleOrDefaultAsync(cancellationToken);
            if (code is null || code.ExpiresAt <= now)
            {
                return IdentityErrors.CodeExpired;
            }

            var untilNewCode = code.CreatedAt + _settings.ResendInterval - now;
            if (code.Attempts >= _settings.MaxAttemptsPerCode)
            {
                return IdentityErrors.TooManyAttempts.WithRetryAfter(untilNewCode);
            }

            // 3. Count the attempt before comparing. The condition repeats the limit, so even without the lock
            //    parallel guesses could not take more than MaxAttemptsPerCode.
            var counted = await db.OtpCodes
                .Where(c => c.Id == code.Id && c.ClosedAt == null && c.Attempts < _settings.MaxAttemptsPerCode)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Attempts, c => c.Attempts + 1), cancellationToken);
            if (counted == 0)
            {
                return IdentityErrors.TooManyAttempts.WithRetryAfter(untilNewCode);
            }

            if (!secrets.CodeMatches(code.CodeHash, command.Phone, command.Code))
            {
                await transaction.CommitAsync(cancellationToken);   // the wrong attempt must stay counted
                var left = Math.Min(_settings.MaxAttemptsPerCode - (code.Attempts + 1), phoneLeft - 1);
                return left > 0
                    ? IdentityErrors.InvalidCode.WithDetail("attemptsLeft", left)
                    : IdentityErrors.TooManyAttempts.WithRetryAfter(untilNewCode);
            }

            // 4. Right code: close it, then the account.
            await db.OtpCodes
                .Where(c => c.Id == code.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ClosedAt, now).SetProperty(c => c.VerifiedAt, now), cancellationToken);

            var user = await UserLock.ByPhoneAsync(db, command.Phone, cancellationToken);
            var isNewUser = user is null;
            var roles = new List<string>();
            if (user is null)
            {
                user = User.Register(Guid.NewGuid(), command.Phone, now);
                db.Users.Add(user);
                db.UserRoles.Add(new UserRole { UserId = user.Id, Role = Roles.Player });
                roles.Add(Roles.Player);
            }
            else
            {
                roles.AddRange(await UserRoles.OfAsync(db, user.Id, cancellationToken));
            }

            // The configuration makes the first admin. It does not undo a decision: once an admin took the role away,
            // only an admin gives it back.
            if (_settings.AdminPhones.Contains(command.Phone, StringComparer.Ordinal) && !roles.Contains(Roles.Admin)
                && !await db.AdminActions.AnyAsync(
                    a => a.UserId == user.Id && a.Action == AdminActionType.RoleRevoked && a.Role == Roles.Admin,
                    cancellationToken))
            {
                db.UserRoles.Add(new UserRole { UserId = user.Id, Role = Roles.Admin });
                roles.Add(Roles.Admin);
            }

            if (user.IsBlockedAt(now))
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);   // the code is used up either way
                return IdentityErrors.UserBlocked(user.BlockedUntil, user.BlockReason);
            }

            roles.Sort(StringComparer.Ordinal);
            var session = sessions.Issue(user, roles, familyId: Guid.NewGuid(), now);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new SignedIn(session, new UserDto(user.Id, user.Phone, roles), isNewUser, now);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("auth/otp/verify", async (
                    Request request,
                    HttpContext http,
                    ICommandHandler<Command, SignedIn> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(request.Phone, request.Code, request.Client), cancellationToken);
                    return result.Match(
                        signedIn => AuthHttp.Session(http, signedIn, web: request.Client == Web),
                        CustomResults.Problem);
                })
                .WithTags("Auth")
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.AuthVerify)
                .Produces<SessionResponse>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
