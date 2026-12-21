using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Models;

namespace NNA.Engineering.TeamFloor.Application.Common.Interfaces;

/// <summary>Where the snapshot is kept: the static website's blob in Azure, a file on a laptop.</summary>
public interface ISnapshotStore
{
    /// <summary>What is stored now, or null when nothing is.</summary>
    /// <exception cref="SnapshotStoreException">The store could not be read.</exception>
    Task<StoredSnapshot?> ReadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stores <paramref name="data"/> if nothing has been written since the read that returned
    /// <paramref name="etag"/>; a null ETag means "only if nothing is stored yet".
    /// </summary>
    /// <exception cref="SnapshotConflictException">Someone else wrote since that read.</exception>
    /// <exception cref="SnapshotStoreException">The store could not be written.</exception>
    Task WriteAsync(ReadOnlyMemory<byte> data, string? etag, CancellationToken cancellationToken);
}
