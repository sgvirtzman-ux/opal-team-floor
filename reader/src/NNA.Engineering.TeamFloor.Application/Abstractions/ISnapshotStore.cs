using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Abstractions;

/// <summary>Where the snapshot is kept for the floor (Blob Storage, in production).</summary>
public interface ISnapshotStore
{
    /// <summary>The stored snapshot and its version, or null when there is none.</summary>
    Task<StoredSnapshot?> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Writes the snapshot only if the stored one is still <paramref name="expectedVersion"/> (or, when that is
    /// null, only if nothing is stored). Returns false, writing nothing, when another writer got there first.
    /// </summary>
    Task<bool> TryPutAsync(TeamSnapshot snapshot, string? expectedVersion, CancellationToken cancellationToken);
}

/// <param name="Snapshot">The snapshot, or null when what is stored isn't one this reader can use.</param>
/// <param name="Version">The stored content's version (an ETag), for a conditional write.</param>
public sealed record StoredSnapshot(TeamSnapshot? Snapshot, string Version);
