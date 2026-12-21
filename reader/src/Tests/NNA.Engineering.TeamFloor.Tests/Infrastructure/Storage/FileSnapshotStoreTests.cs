using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Infrastructure.Storage;

namespace NNA.Engineering.TeamFloor.Tests.Infrastructure.Storage;

/// <summary>The local file store, for floor work on a laptop.</summary>
public sealed class FileSnapshotStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "teamfloor-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task It_writes_whole_files_and_reads_them_back()
    {
        var store = new FileSnapshotStore(Path.Combine(_folder, "web", "snapshot.json"));
        Assert.Null(await store.ReadAsync(CancellationToken.None));

        await store.WriteAsync("{\"format\":1}"u8.ToArray(), null, CancellationToken.None);
        var stored = await store.ReadAsync(CancellationToken.None);

        Assert.Equal("{\"format\":1}"u8.ToArray(), stored!.Data.ToArray());
        Assert.Equal(["snapshot.json"], Directory.GetFiles(Path.Combine(_folder, "web")).Select(Path.GetFileName));  // no temp file left behind
    }

    [Fact]
    public async Task A_write_from_a_stale_read_is_a_conflict()
    {
        var store = new FileSnapshotStore(Path.Combine(_folder, "snapshot.json"));
        await store.WriteAsync("one"u8.ToArray(), null, CancellationToken.None);
        var first = await store.ReadAsync(CancellationToken.None);
        await store.WriteAsync("two"u8.ToArray(), first!.ETag, CancellationToken.None);

        await Assert.ThrowsAsync<SnapshotConflictException>(() => store.WriteAsync("three"u8.ToArray(), first.ETag, CancellationToken.None));
        await Assert.ThrowsAsync<SnapshotConflictException>(() => store.WriteAsync("three"u8.ToArray(), null, CancellationToken.None));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
