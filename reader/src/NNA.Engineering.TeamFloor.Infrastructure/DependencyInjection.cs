using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Infrastructure.Jira;
using NNA.Engineering.TeamFloor.Infrastructure.Ledger;
using NNA.Engineering.TeamFloor.Infrastructure.Snapshots;
using Polly;

namespace NNA.Engineering.TeamFloor.Infrastructure;

public static class DependencyInjection
{
    /// <summary>The adapters for the Application's ports, with their settings validated at start-up.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, bool isDevelopment)
    {
        services.AddOptions<JiraOptions>().BindConfiguration(JiraOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<JiraOptions>, JiraOptionsValidator>();
        services.AddOptions<SnapshotStoreOptions>().BindConfiguration(SnapshotStoreOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SnapshotStoreOptions>>(new SnapshotStoreOptionsValidator(isDevelopment));

        services.AddHttpClient<ITicketSource, JiraTicketSource>((sp, http) =>
            {
                http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<JiraOptions>>().Value.SiteRoot + "/");
                http.Timeout = Timeout.InfiniteTimeSpan; // the resilience pipeline times each attempt
            })
            .RemoveAllLoggers() // no request logging: nothing about Jira calls but the outcome reaches a log
            .AddResilienceHandler("jira", (pipeline, context) =>
            {
                var baseDelay = context.ServiceProvider.GetRequiredService<IOptions<JiraOptions>>().Value.RetryBaseDelay;
                pipeline.AddRetry(JiraRetry.Strategy(baseDelay));
                pipeline.AddTimeout(JiraRetry.AttemptTimeout);
            });

        services.AddSingleton<ISnapshotStore>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<SnapshotStoreOptions>>().Value;
            return o.Kind == SnapshotStoreKind.File
                ? new FileSnapshotStore(o.FilePath)
                : new BlobSnapshotStore(new BlobContainerClient(new Uri($"{o.AccountUrl.TrimEnd('/')}/{o.Container}"), new DefaultAzureCredential()), o.BlobName);
        });
        services.AddSingleton<IRebuildLedger, InMemoryRebuildLedger>();
        return services;
    }
}
