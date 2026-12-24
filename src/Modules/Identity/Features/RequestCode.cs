using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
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

/// <summary>POST /auth/otp: sends a 6-digit code. Same answer for new, existing and blocked numbers.</summary>
internal static class RequestCode
{
    /// <summary>The annotation only describes the field in the OpenAPI document; the Validator enforces it.</summary>
    internal sealed record Request(
        [property: RegularExpression(Domain.Phone.Pattern), Description("+994 and 9 digits")] string Phone);

    internal sealed record Response(int ExpiresInSeconds, int ResendInSeconds);

    internal sealed record Command(string Phone, string? Ip) : ICommand<Response>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() =>
            RuleFor(c => c.Phone).Must(Phone.IsValid).WithMessage("The phone must be +994 followed by 9 digits.");
    }

    internal sealed class Handler(
        IdentityDbContext db,
        Secrets secrets,
        ISmsSender sms,
        TimeProvider clock,
        IOptions<IdentityOptions> options) : ICommandHandler<Command, Response>
    {
        private readonly IdentityOptions _settings = options.Value;

        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var code = _settings.TestCode is { } testCode && Phone.IsTest(command.Phone)
                ? testCode
                : Secrets.NewCode();

            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                await OtpLedger.LockAsync(db, command.Phone, cancellationToken);
                var now = clock.GetUtcNow();
                var window = await OtpLedger.LastHourAsync(db, command.Phone, now, cancellationToken);

                // Too many wrong guesses: a fresh code would reset the per-code attempts, so none is sent.
                if (window.Failures >= _settings.FailedVerifiesPerPhonePerHour)
                {
                    return IdentityErrors.TooManyRequests.WithRetryAfter(OtpLedger.UntilWindowFrees(window, now));
                }

                if (window.Newest is { } newest && newest + _settings.ResendInterval > now)
                {
                    return IdentityErrors.TooManyRequests.WithRetryAfter(newest + _settings.ResendInterval - now);
                }

                if (window.Codes >= _settings.CodesPerPhonePerHour)
                {
                    return IdentityErrors.TooManyRequests.WithRetryAfter(OtpLedger.UntilWindowFrees(window, now));
                }

                // The new code replaces the open one (ux_otp_codes_one_open).
                await db.OtpCodes
                    .Where(c => c.Phone == command.Phone && c.ClosedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.ClosedAt, now), cancellationToken);

                db.OtpCodes.Add(OtpCode.Issue(
                    Guid.NewGuid(), command.Phone, secrets.HashCode(command.Phone, code), now, _settings.CodeLifetime, command.Ip));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            // After the commit: a code that was never stored must not reach the phone.
            await sms.SendCodeAsync(command.Phone, code, cancellationToken);

            return new Response((int)_settings.CodeLifetime.TotalSeconds, (int)_settings.ResendInterval.TotalSeconds);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("auth/otp", async (
                    Request request,
                    HttpContext http,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(request.Phone, http.Connection.RemoteIpAddress?.ToString());
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        response => Results.Json(response, statusCode: StatusCodes.Status202Accepted),
                        CustomResults.Problem);
                })
                .WithTags("Auth")
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.AuthCodes)
                .Produces<Response>(StatusCodes.Status202Accepted)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
