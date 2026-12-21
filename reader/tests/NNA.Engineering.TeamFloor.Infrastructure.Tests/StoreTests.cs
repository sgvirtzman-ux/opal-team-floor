using System.Text;
using Azure.Storage.Blobs;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Infrastructure.Ledger;
using NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

namespace NNA.Engineering.TeamFloor.Infrastructure.Tests;

/// <summary>What every store must do; run against each one.</summary>
public abstract class StoreContract
{
    protected static readonly DateTimeOffset T0 = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    protected abstract ISnapshotStore Store { get; }

    protected abstract Task WriteRaw(byte[] content);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nothing_stored_reads_as_nothing() => (await Store.GetAsync(Ct)).ShouldBeNull();

    [Fact]
    public async Task A_written_snapshot_reads_back_with_a_version()
    {
        var snap = TeamSnapshot.Empty(T0);
        (await Store.TryPutAsync(snap, null, Ct)).ShouldBeTrue();
        var stored = await Store.GetAsync(Ct);
        stored!.Snapshot.ShouldBe(snap);
        stored.Version.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_write_from_a_stale_version_writes_nothing()
    {
        await Store.TryPutAsync(TeamSnapshot.Empty(T0), null, Ct);
        var v1 = (await Store.GetAsync(Ct))!.Version;
        (await Store.TryPutAsync(TeamSnapshot.Empty(T0.AddSeconds(1)), v1, Ct)).ShouldBeTrue();
        (await Store.TryPutAsync(TeamSnapshot.Empty(T0.AddSeconds(2)), v1, Ct)).ShouldBeFalse();
        (await Store.GetAsync(Ct))!.Snapshot!.GeneratedAt.ShouldBe(T0.AddSeconds(1));
    }

    [Fact]
    public async Task A_first_write_loses_to_one_that_got_there_first()
    {
        await Store.TryPutAsync(TeamSnapshot.Empty(T0), null, Ct);
        (await Store.TryPutAsync(TeamSnapshot.Empty(T0.AddSeconds(1)), null, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Something_that_isnt_a_snapshot_reads_as_unusable_but_can_be_replaced()
    {
        await WriteRaw(Encoding.UTF8.GetBytes("<html>not json</html>"));
        var stored = await Store.GetAsync(Ct);
        stored!.Snapshot.ShouldBeNull();
        (await Store.TryPutAsync(TeamSnapshot.Empty(T0), stored.Version, Ct)).ShouldBeTrue();
    }
}

public sealed class FileStoreTests : StoreContract, IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("teamfloor-");

    private string Path => System.IO.Path.Combine(_dir.FullName, "web", "snapshot.json");

    protected override ISnapshotStore Store => new FileSnapshotStore(Path);

    protected override Task WriteRaw(byte[] content)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        return File.WriteAllBytesAsync(Path, content);
    }

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public async Task It_leaves_no_temp_file_behind()
    {
        await Store.TryPutAsync(TeamSnapshot.Empty(T0), null, TestContext.Current.CancellationToken);
        Directory.GetFiles(System.IO.Path.GetDirectoryName(Path)!).Select(System.IO.Path.GetFileName).ShouldBe(["snapshot.json"]);
    }
}

/// <summary>
/// Against Azurite, the local Blob Storage emulator. These fail, rather than skip, when it isn't running:
/// start it with <c>npx azurite-blob --skipApiVersionCheck</c>, or set AZURITE_BLOB_CONNECTION_STRING.
/// </summary>
public sealed class BlobStoreTests : StoreContract, IAsyncLifetime
{
    private const string Prefix = "abcdefgh-secret_path";
    private readonly BlobContainerClient _container = new(
        Environment.GetEnvironmentVariable("AZURITE_BLOB_CONNECTION_STRING") ?? "UseDevelopmentStorage=true",
        $"web{Guid.NewGuid():N}");

    protected override ISnapshotStore Store => new BlobSnapshotStore(_container, $"{Prefix}/snapshot.json");

    protected override Task WriteRaw(byte[] content) => _container.GetBlobClient($"{Prefix}/snapshot.json").UploadAsync(new BinaryData(content), overwrite: true);

    public async ValueTask InitializeAsync()
    {
        try
        {
            await _container.CreateAsync();
        }
        catch (Exception e)
        {
            throw new InvalidOperationException("Azurite isn't running: start it with `npx azurite-blob --skipApiVersionCheck` (see the README)", e);
        }
    }

    public async ValueTask DisposeAsync() => await _container.DeleteIfExistsAsync();

    [Fact]
    public async Task It_writes_one_blob_under_the_secret_path_as_json_that_is_revalidated()
    {
        await Store.TryPutAsync(TeamSnapshot.Empty(T0), null, TestContext.Current.CancellationToken);
        var blobs = new List<string>();
        await foreach (var item in _container.GetBlobsAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
            blobs.Add(item.Name);
        }
        blobs.ShouldBe([$"{Prefix}/snapshot.json"]);
        var props = (await _container.GetBlobClient(blobs[0]).GetPropertiesAsync(cancellationToken: TestContext.Current.CancellationToken)).Value;
        (props.ContentType, props.CacheControl).ShouldBe(("application/json; charset=utf-8", "no-cache"));
    }

    [Fact]
    public async Task A_failure_says_what_failed_and_names_no_secret()
    {
        var missing = new BlobContainerClient(
            Environment.GetEnvironmentVariable("AZURITE_BLOB_CONNECTION_STRING") ?? "UseDevelopmentStorage=true", $"gone{Guid.NewGuid():N}");
        var store = new BlobSnapshotStore(missing, $"{Prefix}/snapshot.json");
        (await store.GetAsync(TestContext.Current.CancellationToken)).ShouldBeNull(); // nothing there reads as nothing
        var error = await Should.ThrowAsync<InvalidOperationException>(() => store.TryPutAsync(TeamSnapshot.Empty(T0), null, TestContext.Current.CancellationToken));
        error.Message.ShouldBe("can't write the snapshot blob (HTTP 404, ContainerNotFound)");
        error.InnerException.ShouldBeNull(); // the SDK's own exception carries request details; it isn't passed on
    }

    [Fact]
    public void The_blob_name_comes_from_the_prefix_whatever_its_slashes() =>
        new SnapshotStoreOptions { Prefix = "/abc12345/" }.BlobName.ShouldBe("abc12345/snapshot.json");
}

public class LedgerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void It_remembers_the_last_read_the_last_rebuild_and_the_last_write()
    {
        var ledger = new InMemoryRebuildLedger();
        ledger.Current.ShouldBe(new LedgerState(null, null));
        ledger.ReadStarted(T0);
        ledger.Record(new(RebuildOutcome.Written, T0, true, 1, 1, null, null));
        ledger.Record(new(RebuildOutcome.Unchanged, T0.AddMinutes(1), false, 1, 1, null, null));
        ledger.LastReadStartedAt.ShouldBe(T0);
        ledger.Current.Last!.Outcome.ShouldBe(RebuildOutcome.Unchanged);
        ledger.Current.LastWrittenAt.ShouldBe(T0);
    }

    [Fact]
    public async Task It_is_safe_across_threads()
    {
        var ledger = new InMemoryRebuildLedger();
        await Parallel.ForAsync(0, 1000, TestContext.Current.CancellationToken, (i, ct) =>
        {
            ledger.ReadStarted(T0.AddSeconds(i));
            ledger.Record(new(RebuildOutcome.Written, T0.AddSeconds(i), true, i, 1, null, null));
            ledger.Current.ShouldNotBeNull();
            return ValueTask.CompletedTask;
        });
        ledger.Current.Last.ShouldNotBeNull();
    }
}

public class StoreOptionsTests
{
    [Theory]
    [InlineData("Blob", "https://acct.blob.core.windows.net", "$web", "abcdefgh", false, null)]
    [InlineData("Blob", "http://acct.blob.core.windows.net", "$web", "abcdefgh", false, "SnapshotStore:AccountUrl")]
    [InlineData("Blob", "https://acct.blob.core.windows.net", "$web", "short", false, "SnapshotStore:Prefix")]
    [InlineData("Blob", "https://acct.blob.core.windows.net", "$web", "../../etc", false, "SnapshotStore:Prefix")]
    [InlineData("Blob", "https://acct.blob.core.windows.net", "Bad_Container", "abcdefgh", false, "SnapshotStore:Container")]
    [InlineData("File", "", "$web", "", true, "SnapshotStore:FilePath")]
    [InlineData("File", "", "$web", "", false, "SnapshotStore:Kind=File is for local development only")]
    public void Store_settings_are_checked(string kind, string accountUrl, string container, string prefix, bool development, string? error)
    {
        var options = new SnapshotStoreOptions { Kind = Enum.Parse<SnapshotStoreKind>(kind), AccountUrl = accountUrl, Container = container, Prefix = prefix };
        var result = new SnapshotStoreOptionsValidator(development).Validate(null, options);
        if (error is null)
        {
            result.Succeeded.ShouldBeTrue(result.FailureMessage);
        }
        else
        {
            result.FailureMessage!.ShouldContain(error);
        }
    }
}
