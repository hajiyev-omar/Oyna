using Identity.Domain;
using Microsoft.Extensions.Logging;

namespace Identity.Security;

internal interface ISmsSender
{
    Task SendCodeAsync(string phone, string code, CancellationToken cancellationToken);
}

/// <summary>
/// The stub: writes the code to the log instead of sending it. Allowed only in Development and Testing
/// (checked at start in <see cref="IdentityModule"/>); a real provider replaces it before any other environment.
/// </summary>
internal sealed partial class LoggingSmsSender(ILogger<LoggingSmsSender> logger) : ISmsSender
{
    public Task SendCodeAsync(string phone, string code, CancellationToken cancellationToken)
    {
        LogCode(logger, phone, code);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SMS stub: code {Code} for {Phone}")]
    private static partial void LogCode(ILogger logger, string phone, string code);
}
