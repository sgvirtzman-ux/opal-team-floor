using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

/// <summary>
/// The store the settings choose: Blob Storage (with the app's managed identity), or a file in Development.
/// A plain constructor-registered class, so the message bus can build its handlers ahead of time.
/// </summary>
internal sealed class ConfiguredSnapshotStore(IOptions<SnapshotStoreOptions> options) : ISnapshotStore
{
    private readonly ISnapshotStore _inner = Create(options.Value);

    public Task<StoredSnapshot?> GetAsync(CancellationToken cancellationToken) => _inner.GetAsync(cancellationToken);

    public Task<bool> TryPutAsync(TeamSnapshot snapshot, string? expectedVersion, CancellationToken cancellationToken) =>
        _inner.TryPutAsync(snapshot, expectedVersion, cancellationToken);

    private static ISnapshotStore Create(SnapshotStoreOptions o) => o.Kind == SnapshotStoreKind.File
        ? new FileSnapshotStore(o.FilePath)
        : new BlobSnapshotStore(
            new BlobContainerClient(new Uri($"{o.AccountUrl.TrimEnd('/')}/{o.Container}"), new DefaultAzureCredential()),
            o.BlobName);
}
