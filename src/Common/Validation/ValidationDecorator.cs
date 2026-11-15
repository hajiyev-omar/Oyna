using Common.Messaging;
using FluentValidation;
using SharedKernel;

namespace Common.Validation;

internal static class ValidationDecorator
{
    /// <summary>First failure only; the code is <c>Validation.{Property}</c> so clients can localise it.</summary>
    internal static Error? ToError<T>(IEnumerable<IValidator<T>> validators, T instance)
    {
        var context = new ValidationContext<T>(instance);
        var failure = validators
            .Select(v => v.Validate(context))
            .SelectMany(r => r.Errors)
            .FirstOrDefault(f => f is not null);

        return failure is null
            ? null
            : Error.Validation($"Validation.{failure.PropertyName}", failure.ErrorMessage);
    }

    internal sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> inner,
        IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken) =>
            ToError(validators, command) is { } error
                ? Task.FromResult<Result<TResponse>>(error)
                : inner.Handle(command, cancellationToken);
    }

    internal sealed class VoidCommandHandler<TCommand>(
        ICommandHandler<TCommand> inner,
        IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public Task<Result> Handle(TCommand command, CancellationToken cancellationToken) =>
            ToError(validators, command) is { } error
                ? Task.FromResult<Result>(error)
                : inner.Handle(command, cancellationToken);
    }
}
