namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>Whether a freshly built snapshot should replace the stored one.</summary>
public static class WritePolicy
{
    /// <summary>
    /// Write when there's nothing usable stored, when the content changed, or when the stored one is at
    /// least <paramref name="heartbeat"/> old (or dated in the future). The heartbeat keeps the snapshot's
    /// age honest, so the floor can tell a quiet team from a reader that has stopped.
    /// </summary>
    public static bool ShouldWrite(TeamSnapshot fresh, TeamSnapshot? stored, DateTimeOffset now, TimeSpan heartbeat)
    {
        if (stored is null || !fresh.HasSameContentAs(stored))
        {
            return true;
        }
        var age = SnapshotTime.Of(now) - stored.GeneratedAt;
        return age < TimeSpan.Zero || age >= heartbeat;
    }
}
