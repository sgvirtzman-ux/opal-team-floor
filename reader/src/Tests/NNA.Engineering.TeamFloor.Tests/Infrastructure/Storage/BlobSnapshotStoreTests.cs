using System.Net;
using System.Text;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Storage.Blobs;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Infrastructure.Options;
using NNA.Engineering.TeamFloor.Infrastructure.Storage;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Infrastructure.Storage;

/// <summary>
/// The blob store against a stub HTTP transport, so the assertions are on what really goes over the
/// wire. Ported from <c>TheBlobStore</c>.
/// </summary>
public sealed class BlobSnapshotStoreTests : IDisposable
{
    private readonly StubStorage _storage = new();

    [Fact]
    public async Task It_writes_one_blob_under_the_secret_path_as_json_that_is_revalidated()
    {
        await Store().WriteAsync("{}"u8.ToArray(), "\"0x1\"", CancellationToken.None);

        var put = Assert.Single(_storage.Requests);
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal("https://acct.blob.core.windows.net/$web/abc/snapshot.json", put.Uri.GetLeftPart(UriPartial.Path));
        Assert.Equal("application/json", put.Headers["x-ms-blob-content-type"]);
        Assert.Equal("no-cache", put.Headers["x-ms-blob-cache-control"]);
        Assert.Equal("\"0x1\"", put.Headers["If-Match"]);
        Assert.Equal("{}", put.Body);
    }

    [Fact]
    public async Task The_first_write_only_happens_if_there_is_still_no_blob()
    {
        await Store().WriteAsync("{}"u8.ToArray(), null, CancellationToken.None);

        Assert.Equal("*", _storage.Requests.Single().Headers["If-None-Match"]);
    }

    [Fact]
    public async Task It_reads_the_blob_and_its_etag_and_no_blob_yet_is_null()
    {
        _storage.Next = (HttpStatusCode.OK, "BlockBlob", """{"format":1}""");
        var stored = await Store().ReadAsync(CancellationToken.None);
        Assert.Equal(("""{"format":1}""", "\"0x1\""), (Encoding.UTF8.GetString(stored!.Data.Span), stored.ETag));

        _storage.Next = (HttpStatusCode.NotFound, "BlobNotFound", string.Empty);
        Assert.Null(await Store().ReadAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.PreconditionFailed, "ConditionNotMet")]
    [InlineData(HttpStatusCode.Conflict, "BlobAlreadyExists")]
    public async Task A_lost_conditional_write_is_a_conflict(HttpStatusCode status, string code)
    {
        _storage.Next = (status, code, string.Empty);

        await Assert.ThrowsAsync<SnapshotConflictException>(() => Store().WriteAsync("{}"u8.ToArray(), "\"0x0\"", CancellationToken.None));
    }

    [Fact]
    public async Task A_failure_names_the_status_and_code_and_no_secret()
    {
        _storage.Next = (HttpStatusCode.Forbidden, "AuthorizationPermissionMismatch", $"{FakeJira.Sentinel} sig=abc");

        var error = await Assert.ThrowsAsync<SnapshotStoreException>(() => Store().WriteAsync("{}"u8.ToArray(), null, CancellationToken.None));

        Assert.Equal("can't write the snapshot blob (HTTP 403 AuthorizationPermissionMismatch)", error.Message);
        Assert.DoesNotContain(FakeJira.Sentinel, error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("fake-token", error.ToString(), StringComparison.Ordinal);
    }

    public void Dispose() => _storage.Dispose();

    private BlobSnapshotStore Store()
    {
        var options = new BlobOptions { AccountUrl = "https://acct.blob.core.windows.net", Prefix = "/abc/" };
        var clientOptions = new BlobClientOptions { Transport = new HttpClientTransport(new HttpClient(_storage)) };
        clientOptions.Retry.MaxRetries = 0;
        return new BlobSnapshotStore(BlobSnapshotStore.CreateClient(options, new FakeCredential(), clientOptions));
    }

    private sealed class FakeCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
            => new("fake-token", DateTimeOffset.MaxValue);

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
            => ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }

    private sealed record Seen(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers, string Body);

    /// <summary>Storage, as far as these tests need it: the next answer, and every request seen.</summary>
    private sealed class StubStorage : HttpMessageHandler
    {
        public (HttpStatusCode Status, string CodeOrType, string Body)? Next { get; set; }

        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Seen(request.Method, request.RequestUri!, headers, body));

            var (status, codeOrType, answer) = Next ?? (request.Method == HttpMethod.Put ? HttpStatusCode.Created : HttpStatusCode.OK, "BlockBlob", string.Empty);
            var failed = (int)status >= 400;
            var content = failed
                ? new StringContent($"<?xml version=\"1.0\" encoding=\"utf-8\"?><Error><Code>{codeOrType}</Code><Message>{answer}</Message></Error>", Encoding.UTF8, "application/xml")
                : new StringContent(answer, Encoding.UTF8, "application/json");
            var response = new HttpResponseMessage(status) { Content = content, RequestMessage = request };
            response.Headers.TryAddWithoutValidation("ETag", "\"0x1\"");
            response.Headers.TryAddWithoutValidation("x-ms-request-id", Guid.NewGuid().ToString());
            response.Headers.TryAddWithoutValidation("x-ms-version", "2025-01-05");
            if (failed)
            {
                response.Headers.TryAddWithoutValidation("x-ms-error-code", codeOrType);
            }
            else
            {
                response.Headers.TryAddWithoutValidation("x-ms-blob-type", codeOrType);
                response.Content.Headers.LastModified = DateTimeOffset.UtcNow;
            }

            return response;
        }
    }
}
