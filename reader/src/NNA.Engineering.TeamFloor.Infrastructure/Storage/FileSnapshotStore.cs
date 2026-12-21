using System.Security.Cryptography;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;

namespace NNA.Engineering.TeamFloor.Infrastructure.Storage;

/// <summary>
/// The snapshot as a local file, for working on the floor against real tickets with no Azure.
/// It writes a temp file and renames it, so a static server never serves half a snapshot. The
/// ETag is the content's hash.
/// </summary>
internal sealed class FileSnapshotStore(string path) : ISnapshotStore
{
    public string Path { get; } = System.IO.Path.GetFullPath(path);

    public async Task<StoredSnapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var data = await File.ReadAllBytesAsync(Path, cancellationToken).ConfigureAwait(false);
            return new StoredSnapshot(data, ETagOf(data));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SnapshotStoreException($"can't read the snapshot file ({e.GetType().Name})");
        }
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, string? etag, CancellationToken cancellationToken)
    {
        var current = await ReadAsync(cancellationToken).ConfigureAwait(false);
        if (current?.ETag != etag)
        {
            throw new SnapshotConflictException();
        }

        try
        {
            var folder = System.IO.Path.GetDirectoryName(Path)!;
            Directory.CreateDirectory(folder);
            var temp = System.IO.Path.Combine(folder, $".snapshot-{Guid.NewGuid():N}.tmp");
            await File.WriteAllBytesAsync(temp, data, cancellationToken).ConfigureAwait(false);
            File.Move(temp, Path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SnapshotStoreException($"can't write the snapshot file ({e.GetType().Name})");
        }
    }

    private static string ETagOf(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));
}
