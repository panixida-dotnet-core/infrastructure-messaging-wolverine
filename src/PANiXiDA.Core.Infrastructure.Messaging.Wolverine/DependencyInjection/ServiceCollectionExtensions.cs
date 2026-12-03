using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using PANiXiDA.Core.Application.Messaging.Scheduling;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Modularity;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.OutboxDispatcher;

using System.Diagnostics.CodeAnalysis;

using Wolverine.EntityFrameworkCore;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.DependencyInjection;

/// <summary>
/// Provides dependency injection helpers for PANiXiDA mediator integration backed by Wolverine.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PANiXiDA mediator, event bus, and scheduler adapters and enables EF Core outbox batching.
    /// </summary>
    /// <typeparam name="TDbContext">The EF Core DbContext type used by the Wolverine outbox.</typeparam>
    /// <param name="services">The application service collection.</param>
    /// <returns>The same service collection instance for fluent configuration.</returns>
    public static IServiceCollection AddWolverineMediator<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors |
            DynamicallyAccessedMemberTypes.NonPublicConstructors |
            DynamicallyAccessedMemberTypes.PublicProperties)] TDbContext>(
        this IServiceCollection services)
        where TDbContext : DbContext
    {
        services.AddDbContextWithWolverineIntegration<TDbContext>(static _ => { });
        services.TryAddScoped<IMediator, WolverineMediator>();
        services.TryAddScoped<IEventBus, WolverineEventBus>();
        services.TryAddScoped<IOutboxDispatcher, EfCoreOutboxDispatcher<TDbContext>>();
        services.TryAddScoped<IScheduler, WolverineScheduler>();

        return services;
    }

    internal static IServiceCollection AddWolverineMediator(
        this IServiceCollection services,
        WolverineModuleRegistry moduleRegistry)
    {
        services.TryAddScoped<IMediator, WolverineMediator>();
        services.TryAddScoped<IEventBus, WolverineEventBus>();
        services.TryAddScoped<IScheduler, WolverineScheduler>();

        services.TryAddScoped(serviceProvider =>
            new WolverineModuleExecutionContext(
                serviceProvider,
                moduleRegistry));

        foreach (var registration in moduleRegistry.Registrations)
        {
            registration.ConfigureDbContext(services);
            services.TryAdd(registration.OutboxDispatcher);
        }

        services.TryAddScoped<WolverineModuleUnitOfWork>();
        services.TryAddScoped<WolverineModuleOutboxDispatcher>();

        services.AddScoped<IUnitOfWork>(serviceProvider =>
            serviceProvider.GetRequiredService<WolverineModuleUnitOfWork>());
        services.AddScoped<IOutboxDispatcher>(serviceProvider =>
            serviceProvider.GetRequiredService<WolverineModuleOutboxDispatcher>());

        return services;
    }
}
