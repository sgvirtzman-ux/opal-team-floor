using System.Security.Cryptography;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

/// <summary>
/// The snapshot as a local file, for working on the floor without Azure. Writes a temp file and renames it,
/// so a static server never serves half a snapshot. Its version is a hash of the file.
/// </summary>
internal sealed class FileSnapshotStore(string path) : ISnapshotStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<StoredSnapshot?> GetAsync(CancellationToken cancellationToken)
    {
        var bytes = await ReadAsync(cancellationToken);
        return bytes is null ? null : new StoredSnapshot(SnapshotJson.TryRead(bytes), Version(bytes));
    }

    public async Task<bool> TryPutAsync(TeamSnapshot snapshot, string? expectedVersion, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var current = await ReadAsync(cancellationToken);
            if ((current is null ? null : Version(current)) != expectedVersion)
            {
                return false;
            }
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            var temp = Path.Combine(Path.GetDirectoryName(full)!, $".snapshot-{Guid.NewGuid():N}.tmp");
            await File.WriteAllBytesAsync(temp, SnapshotJson.Write(snapshot), cancellationToken);
            File.Move(temp, full, overwrite: true);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<byte[]?> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static string Version(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
