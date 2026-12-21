namespace NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;

/// <summary>
/// When the last Jira read started. A rebuild requested before then is covered by that read:
/// anything that changed before the request was already in Jira when the read began.
/// </summary>
public sealed class RebuildTracker
{
    private long _lastReadStartTicks = long.MinValue;

    public DateTimeOffset? LastReadStarted
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastReadStartTicks);
            return ticks == long.MinValue ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    public bool Covers(DateTimeOffset requestedAt)
        => LastReadStarted is { } started && requestedAt < started;

    public void ReadStarting(DateTimeOffset now)
        => Interlocked.Exchange(ref _lastReadStartTicks, now.UtcTicks);
}
