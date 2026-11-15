using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Common.Messaging;

public static class HandlerRegistration
{
    /// <summary>Registers every handler of a module assembly, internal ones included. Decorators are added once, see <see cref="AddHandlerDecorators"/>.</summary>
    public static IServiceCollection AddModuleHandlers(this IServiceCollection services, Assembly assembly)
    {
        services.Scan(scan => scan.FromAssemblies(assembly)
            .AddClasses(classes => classes.AssignableToAny(
                typeof(ICommandHandler<>), typeof(ICommandHandler<,>), typeof(IQueryHandler<,>)), publicOnly: false)
            .AsImplementedInterfaces()
            .WithScopedLifetime());
        return services;
    }

    /// <summary>
    /// Wraps all registered command handlers in validation and logging. Call once, after every module is added:
    /// decorating per module would wrap the handlers of earlier modules a second time.
    /// </summary>
    public static IServiceCollection AddHandlerDecorators(this IServiceCollection services)
    {
        services.TryDecorate(typeof(ICommandHandler<,>), typeof(Validation.ValidationDecorator.CommandHandler<,>));
        services.TryDecorate(typeof(ICommandHandler<,>), typeof(Logging.LoggingDecorator.CommandHandler<,>));
        services.TryDecorate(typeof(ICommandHandler<>), typeof(Validation.ValidationDecorator.VoidCommandHandler<>));
        services.TryDecorate(typeof(ICommandHandler<>), typeof(Logging.LoggingDecorator.VoidCommandHandler<>));
        return services;
    }
}
