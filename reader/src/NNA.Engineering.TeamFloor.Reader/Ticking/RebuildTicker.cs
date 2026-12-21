using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;
using Wolverine;

namespace NNA.Engineering.TeamFloor.Reader.Ticking;

/// <summary>Puts a rebuild request on the bus.</summary>
public interface IRebuildRequester
{
    Task RequestAsync(RebuildSnapshot request, CancellationToken cancellationToken);
}

internal sealed class BusRebuildRequester(IServiceScopeFactory scopes) : IRebuildRequester
{
    public async Task RequestAsync(RebuildSnapshot request, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IMessageBus>().PublishAsync(request);
    }
}

/// <summary>
/// Asks for a rebuild once the app has started, then every <see cref="ReaderOptions.TickSeconds"/>. It catches
/// what the doorbell can't see, and it is the heartbeat that keeps the snapshot's age fresh.
/// </summary>
internal sealed partial class RebuildTicker(
    IRebuildRequester requester,
    TimeProvider clock,
    IOptions<ReaderOptions> options,
    IHostApplicationLifetime lifetime,
    ILogger<RebuildTicker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
        await using (stoppingToken.Register(() => started.TrySetCanceled(stoppingToken)))
        {
            try
            {
                await started.Task;
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.TickSeconds), clock);
        do
        {
            try
            {
                await requester.RequestAsync(new RebuildSnapshot(clock.GetUtcNow(), RebuildReason.Tick), stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogTickFailed(logger, e);
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The ticker couldn't ask for a rebuild; it tries again next tick")]
    private static partial void LogTickFailed(ILogger logger, Exception error);
}
