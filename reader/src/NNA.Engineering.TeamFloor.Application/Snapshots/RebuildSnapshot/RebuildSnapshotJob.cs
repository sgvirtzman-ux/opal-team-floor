using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using Wolverine;

namespace NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;

/// <summary>
/// The tick: publishes <c>RebuildSnapshot(Tick)</c> every <c>Snapshot:TickSeconds</c>. No other work.
/// It catches whatever a lost doorbell missed, and keeps the snapshot's heartbeat going.
/// </summary>
public sealed partial class RebuildSnapshotJob(
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    IOptions<SnapshotOptions> options,
    TimeProvider time,
    ILogger<RebuildSnapshotJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wolverine must be running before anything is published to it.
        await WhenStartedAsync(stoppingToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.TickSeconds), time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await PublishTickAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task PublishTickAsync()
    {
        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
                await bus.PublishAsync(new RebuildSnapshot(time.GetUtcNow(), RebuildTrigger.Tick)).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // A failed tick must not stop the timer: the next one tries again.
        catch (Exception e)
#pragma warning restore CA1031
        {
            LogTickFailed(e.GetType().Name);
        }
    }

    private Task WhenStartedAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        stoppingToken.Register(() => started.TrySetCanceled(stoppingToken));
        return started.Task;
    }

    [LoggerMessage(EventId = 1101, Level = LogLevel.Error, Message = "Couldn't publish the tick ({Failure}); the next one tries again")]
    private partial void LogTickFailed(string failure);
}
