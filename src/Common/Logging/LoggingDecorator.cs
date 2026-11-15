using Common.Messaging;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Common.Logging;

internal static class LoggingDecorator
{
    internal sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> inner,
        ILogger<CommandHandler<TCommand, TResponse>> logger) : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public async Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken)
        {
            var result = await inner.Handle(command, cancellationToken);
            Log(logger, typeof(TCommand).Name, result);
            return result;
        }
    }

    internal sealed class VoidCommandHandler<TCommand>(
        ICommandHandler<TCommand> inner,
        ILogger<VoidCommandHandler<TCommand>> logger) : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken)
        {
            var result = await inner.Handle(command, cancellationToken);
            Log(logger, typeof(TCommand).Name, result);
            return result;
        }
    }

    private static void Log(ILogger logger, string name, Result result)
    {
        if (result.IsSuccess)
        {
            logger.LogInformation("{Command} completed", name);
        }
        else if (result.Error.Type == ErrorType.Failure)
        {
            logger.LogError("{Command} failed unexpectedly: {ErrorCode}", name, result.Error.Code);
        }
        else
        {
            logger.LogInformation("{Command} rejected: {ErrorCode}", name, result.Error.Code);
        }
    }
}
