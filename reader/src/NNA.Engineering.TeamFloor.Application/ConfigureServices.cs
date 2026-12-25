using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NNA.Engineering.TeamFloor.Application.Common.Behaviours;
using NNA.Engineering.TeamFloor.Application.Common.Endpoints;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Application.Snapshots;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using Wolverine;
using Wolverine.ErrorHandling;

namespace NNA.Engineering.TeamFloor.Application;

public static class ConfigureServices
{
    /// <summary>The application's services and endpoints.</summary>
    public static IServiceCollection ConfigureApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SnapshotBuilder>();
        services.AddSingleton<RebuildTracker>();
        services.AddSingleton<FactoryRegistry>();
        services.AddSingleton<FactoryKeys>();
        services.AddEndpoints();
        return services;
    }

    /// <summary>The tick, for the long-running host (not for a one-off run).</summary>
    public static IServiceCollection AddRebuildJob(this IServiceCollection services)
        => services.AddHostedService<RebuildSnapshotJob>();

    /// <summary>
    /// The application's messaging: Wolverine in place of MediatR and MassTransit.
    /// </summary>
    public static WolverineOptions ConfigureMessaging(this WolverineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Discovery.IncludeAssembly(typeof(ConfigureServices).Assembly);

        // One rebuild at a time, in memory. Non-durable on purpose: a lost message costs
        // nothing, because the next tick catches up, so there's no message store.
        options.PublishMessage<RebuildSnapshot>().ToLocalQueue(RebuildSnapshot.Queue);
        options.LocalQueue(RebuildSnapshot.Queue).Sequential();

        // A failed rebuild is logged and dropped, never retried: the next tick is the retry,
        // so a broken store or Jira can't pile up retries.
        options.Policies.OnException<Exception>().Discard();

        options.Policies.AddMiddleware(typeof(SlowMessageMiddleware));
        return options;
    }
}
