namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

/// <summary>How the Jira client waits between tries. A seam, so tests don't wait.</summary>
public interface IRetryDelay
{
    Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken);
}

internal sealed class TimeProviderRetryDelay(TimeProvider time) : IRetryDelay
{
    public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
        => Task.Delay(delay, time, cancellationToken);
}
