using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

/// <summary>
/// The snapshot as one blob, <c>{prefix}/snapshot.json</c>, served by the storage account's static website.
/// Writes are conditional on the blob's ETag, so an older snapshot never replaces a newer one.
/// </summary>
internal sealed class BlobSnapshotStore(BlobContainerClient container, string blobName) : ISnapshotStore
{
    public const string ContentType = "application/json; charset=utf-8";
    public const string CacheControl = "no-cache";

    private readonly BlobClient _blob = container.GetBlobClient(blobName);

    public async Task<StoredSnapshot?> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var download = await _blob.DownloadContentAsync(cancellationToken);
            return new StoredSnapshot(SnapshotJson.TryRead(download.Value.Content.ToMemory().Span), download.Value.Details.ETag.ToString());
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
            return null;
        }
        catch (RequestFailedException e)
        {
            throw Failure("read", e);
        }
    }

    public async Task<bool> TryPutAsync(TeamSnapshot snapshot, string? expectedVersion, CancellationToken cancellationToken)
    {
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = ContentType, CacheControl = CacheControl },
            Conditions = expectedVersion is null
                ? new BlobRequestConditions { IfNoneMatch = ETag.All }
                : new BlobRequestConditions { IfMatch = new ETag(expectedVersion) },
        };
        try
        {
            await _blob.UploadAsync(new BinaryData(SnapshotJson.Write(snapshot)), options, cancellationToken);
            return true;
        }
        catch (RequestFailedException e) when (e.Status is 409 or 412)
        {
            return false; // another writer got there first
        }
        catch (RequestFailedException e)
        {
            throw Failure("write", e);
        }
    }

    // The status and Azure's error code only: the SDK's own message carries request details.
    private static InvalidOperationException Failure(string what, RequestFailedException e) =>
        new($"can't {what} the snapshot blob (HTTP {e.Status}{(e.ErrorCode is { } code ? ", " + code : "")})");
}
