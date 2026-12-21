using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Infrastructure;

namespace NNA.Engineering.TeamFloor.Api.Common;

/// <summary>
/// One rebuild from a terminal, then exit: <c>dotnet run -- --once --out ../../../web/snapshot.json</c>.
/// Reads the same settings as the app. Exit codes: 0 written or unchanged, 1 Jira failed, 2 anything else.
/// </summary>
internal static class RunOnce
{
    public const string Switch = "--once";

    public static async Task<int> RunAsync(string[] args)
    {
        var settings = args.Where(a => a != Switch).ToArray();
        var builder = Host.CreateApplicationBuilder(settings);
        builder.Configuration.AddUserSecrets<Program>(optional: true);
        builder.Configuration.AddCommandLine(settings, new Dictionary<string, string> { ["--out"] = "Snapshot:OutFile" });

        builder.Services.ConfigureApplication();
        builder.Services.ConfigureInfrastructure(builder.Configuration);
        builder.Services.AddTransient<RebuildSnapshotHandler>();

        using var host = builder.Build();
        try
        {
            await host.StartAsync().ConfigureAwait(false);
        }
        catch (OptionsValidationException e)
        {
            await Console.Error.WriteLineAsync("teamfloor: " + string.Join("; ", e.Failures)).ConfigureAwait(false);
            return 2;
        }
        catch (InvalidOperationException e)
        {
            // A setting that isn't the right type, like a number that isn't one. The message names the setting.
            await Console.Error.WriteLineAsync("teamfloor: " + e.Message).ConfigureAwait(false);
            return 2;
        }

        var handler = host.Services.GetRequiredService<RebuildSnapshotHandler>();
        var outcome = await handler.RebuildAsync(new RebuildSnapshot(TimeProvider.System.GetUtcNow(), RebuildTrigger.Tick), CancellationToken.None).ConfigureAwait(false);
        await host.StopAsync().ConfigureAwait(false);

        await Console.Out.WriteLineAsync($"teamfloor: {outcome}").ConfigureAwait(false);
        return outcome switch
        {
            RebuildOutcome.Written or RebuildOutcome.Unchanged => 0,
            RebuildOutcome.JiraFailed => 1,
            _ => 2,
        };
    }
}
