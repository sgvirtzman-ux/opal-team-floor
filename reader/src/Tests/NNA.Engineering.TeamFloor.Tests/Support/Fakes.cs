using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Infrastructure.Jira;
using NNA.Engineering.TeamFloor.Infrastructure.Options;

namespace NNA.Engineering.TeamFloor.Tests.Support;

/// <summary>Records every wait instead of waiting.</summary>
internal sealed class RecordingDelay : IRetryDelay
{
    public List<TimeSpan> Waits { get; } = [];

    public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        Waits.Add(delay);
        return Task.CompletedTask;
    }
}

/// <summary>An in-memory store with real ETag rules, that keeps every write.</summary>
internal sealed class MemorySnapshotStore : ISnapshotStore
{
    private readonly Lock _gate = new();
    private int _version;

    public MemorySnapshotStore(byte[]? data = null)
    {
        Data = data;
    }

    public byte[]? Data { get; private set; }

    public List<byte[]> Writes { get; } = [];

    public bool FailReads { get; set; }

    public bool FailWrites { get; set; }

    /// <summary>Someone else writes between this reader's read and its write.</summary>
    public bool SomeoneElseWritesFirst { get; set; }

    public Task<StoredSnapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (FailReads)
            {
                throw new SnapshotStoreException("can't read the snapshot blob (HTTP 403 AuthorizationPermissionMismatch)");
            }

            return Task.FromResult(Data is null ? null : new StoredSnapshot(Data, ETag()));
        }
    }

    public Task WriteAsync(ReadOnlyMemory<byte> data, string? etag, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (FailWrites)
            {
                throw new SnapshotStoreException("can't write the snapshot blob (HTTP 503 ServerBusy)");
            }

            if (SomeoneElseWritesFirst)
            {
                SomeoneElseWritesFirst = false;
                Data = "{\"someone\":\"else\"}"u8.ToArray();
                _version++;
            }

            var current = Data is null ? null : ETag();
            if (current != etag)
            {
                throw new SnapshotConflictException();
            }

            Data = data.ToArray();
            Writes.Add(Data);
            _version++;
            return Task.CompletedTask;
        }
    }

    private string ETag() => $"\"v{_version}\"";
}

/// <summary>The factories' keys, as whatever the test last set; counts the reads and can be made to fail.</summary>
internal sealed class FakeKeySource : IFactoryKeySource
{
    public Dictionary<string, string> Keys { get; } = new(StringComparer.Ordinal);

    public int Reads { get; private set; }

    public string? FailWith { get; set; }

    public Task<IReadOnlyDictionary<string, string>> LoadAsync(CancellationToken cancellationToken)
    {
        Reads++;
        return FailWith is { } failure
            ? throw new FactoryKeysException(failure)
            : Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Keys, StringComparer.Ordinal));
    }
}

internal static class Settings
{
    public static JiraOptions Jira(string site = TestData.Site, string token = TestData.Token, string stageField = "Factory stage")
    {
        var jira = new JiraOptions { Site = site, Email = "reader@example.com", Token = token, StageField = stageField };
        jira.Projects.Add("PROJ");
        jira.Projects.Add("OPS");
        return jira;
    }

    public static IOptions<SnapshotOptions> Snapshot(int doneHideDays = 7) => Options.Create(new SnapshotOptions { DoneHideDays = doneHideDays });
}

/// <summary>Hands out clients over one handler, the way <c>AddHttpClient</c> would configure them.</summary>
internal sealed class StubHttpClientFactory(HttpMessageHandler handler, string site) : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
        => new(handler, disposeHandler: false) { BaseAddress = new Uri(site + "/") };
}
