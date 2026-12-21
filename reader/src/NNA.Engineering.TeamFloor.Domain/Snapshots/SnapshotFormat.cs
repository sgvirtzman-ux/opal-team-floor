namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>The snapshot format this reader writes, and the factory property formats it understands.</summary>
public static class SnapshotFormat
{
    /// <summary>The team snapshot's <c>format</c> (the epic's §5).</summary>
    public const int Current = 1;

    /// <summary>The <c>format</c> of the <c>opal.factory.job</c> property that this reader can read.</summary>
    public const int Property = 1;
}
