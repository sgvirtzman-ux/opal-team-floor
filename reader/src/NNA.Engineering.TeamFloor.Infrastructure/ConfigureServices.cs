using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Infrastructure.Factories;
using NNA.Engineering.TeamFloor.Infrastructure.Jira;
using NNA.Engineering.TeamFloor.Infrastructure.Options;
using NNA.Engineering.TeamFloor.Infrastructure.Storage;

namespace NNA.Engineering.TeamFloor.Infrastructure;

public static class ConfigureServices
{
    /// <summary>
    /// Jira, the store and their settings, each validated at startup. With <c>Snapshot:OutFile</c>
    /// set, the snapshot goes to that file and the <c>Blob</c> settings aren't needed.
    /// </summary>
    public static IServiceCollection ConfigureInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<JiraOptions>()
            .BindSafely(configuration.GetSection(JiraOptions.Section))
            .PostConfigure(jira =>
            {
                jira.Site = jira.Site.Trim().TrimEnd('/');
                jira.StageField = jira.StageField.Trim();
                jira.PropertyKey = jira.PropertyKey.Trim();

                // Jira:Projects may also be one comma-separated value, like "PROJ,OPS".
                var list = configuration[$"{JiraOptions.Section}:Projects"];
                if (jira.Projects.Count == 0 && !string.IsNullOrWhiteSpace(list))
                {
                    foreach (var key in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        jira.Projects.Add(key);
                    }
                }
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JiraOptions>, JiraOptionsValidator>();

        services.AddOptions<SnapshotOptions>()
            .BindSafely(configuration.GetSection(SnapshotOptions.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<SnapshotOptions>, SnapshotOptionsValidator>();

        services.AddSingleton<IRetryDelay, TimeProviderRetryDelay>();
        services.AddHttpClient(JiraClient.HttpClientName, (provider, http) =>
        {
            var jira = provider.GetRequiredService<IOptions<JiraOptions>>().Value;
            http.BaseAddress = new Uri(jira.Site + "/");
            http.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddTransient<IJiraClient, JiraClient>();

        var outFile = configuration[$"{SnapshotOptions.Section}:{nameof(SnapshotOptions.OutFile)}"];
        if (!string.IsNullOrWhiteSpace(outFile))
        {
            services.AddSingleton<ISnapshotStore>(new FileSnapshotStore(outFile));
            return services;
        }

        services.AddOptions<BlobOptions>()
            .BindSafely(configuration.GetSection(BlobOptions.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<BlobOptions>, BlobOptionsValidator>();
        services.AddSingleton<ISnapshotStore>(provider =>
        {
            var blob = provider.GetRequiredService<IOptions<BlobOptions>>().Value;
            return new BlobSnapshotStore(BlobSnapshotStore.CreateClient(blob, new DefaultAzureCredential()));
        });
        return services;
    }

    /// <summary>The doorbell's settings, for the long-running host.</summary>
    public static IServiceCollection AddDoorbellOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DoorbellOptions>()
            .BindSafely(configuration.GetSection(DoorbellOptions.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DoorbellOptions>, DoorbellOptionsValidator>();
        return services;
    }

    /// <summary>
    /// Where the factories' heartbeat keys come from, for the long-running host: Key Vault when
    /// <c>Factories:KeyVaultUrl</c> is set, else the <c>Factories:Keys</c> settings.
    /// </summary>
    public static IServiceCollection AddFactoryKeys(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<FactoryOptions>()
            .BindSafely(configuration.GetSection(FactoryOptions.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<FactoryOptions>, FactoryOptionsValidator>();

        var vault = configuration[$"{FactoryOptions.Section}:{nameof(FactoryOptions.KeyVaultUrl)}"];
        if (string.IsNullOrWhiteSpace(vault))
        {
            services.AddSingleton<IFactoryKeySource, ConfiguredFactoryKeySource>();
            return services;
        }

        services.AddSingleton<IFactoryKeySource>(provider =>
        {
            var factories = provider.GetRequiredService<IOptions<FactoryOptions>>().Value;
            return new KeyVaultFactoryKeySource(KeyVaultFactoryKeySource.CreateClient(factories.KeyVaultUrl, new DefaultAzureCredential()));
        });
        return services;
    }
}
