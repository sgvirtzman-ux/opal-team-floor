namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>Snapshot times are UTC, to the second: that is all the stored format keeps.</summary>
public static class SnapshotTime
{
    public static DateTimeOffset Of(DateTimeOffset when)
    {
        var utc = when.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }
}
