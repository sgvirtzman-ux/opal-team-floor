using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Infrastructure.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Storage;

/// <summary>
/// The snapshot as one blob in the static website's container, at <c>&lt;prefix&gt;/snapshot.json</c>.
/// No key and no SAS: the app's managed identity in Azure, your own sign-in on a laptop. The
/// identity needs Storage Blob Data Contributor on the container, and nothing more.
/// </summary>
internal sealed class BlobSnapshotStore(BlobClient blob) : ISnapshotStore
{
    public const string FileName = "snapshot.json";

    public static string BlobName(string prefix)
        => $"{prefix.Trim('/')}/{FileName}".TrimStart('/');

    public static BlobClient CreateClient(BlobOptions options, TokenCredential credential, BlobClientOptions? clientOptions = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new BlobServiceClient(new Uri(options.AccountUrl), credential, clientOptions)
            .GetBlobContainerClient(options.Container)
            .GetBlobClient(BlobName(options.Prefix));
    }

    public async Task<StoredSnapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var download = await blob.DownloadContentAsync(cancellationToken).ConfigureAwait(false);
            return new StoredSnapshot(download.Value.Content.ToMemory(), download.Value.Details.ETag.ToString());
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
            return null;
        }
        catch (RequestFailedException e)
        {
            throw new SnapshotStoreException($"can't read the snapshot blob ({Describe(e)})");
        }
        catch (AuthenticationFailedException)
        {
            throw new SnapshotStoreException("can't sign in to storage (check the app's managed identity)");
        }
    }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, string? etag, CancellationToken cancellationToken)
    {
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json", CacheControl = "no-cache" },
            Conditions = etag is null
                ? new BlobRequestConditions { IfNoneMatch = ETag.All }
                : new BlobRequestConditions { IfMatch = new ETag(etag) },
        };

        try
        {
            await blob.UploadAsync(BinaryData.FromBytes(data), options, cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException e) when (e.Status == 412 || (e.Status == 409 && e.ErrorCode == "BlobAlreadyExists"))
        {
            throw new SnapshotConflictException();
        }
        catch (RequestFailedException e)
        {
            throw new SnapshotStoreException($"can't write the snapshot blob ({Describe(e)})");
        }
        catch (AuthenticationFailedException)
        {
            throw new SnapshotStoreException("can't sign in to storage (check the app's managed identity)");
        }
    }

    // Storage's status and error code (like "HTTP 403 AuthorizationPermissionMismatch"): never its message,
    // which can echo the request.
    private static string Describe(RequestFailedException e)
        => e.ErrorCode is { Length: > 0 } code ? $"HTTP {e.Status} {code}" : $"HTTP {e.Status}";
}
