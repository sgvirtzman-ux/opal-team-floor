using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Application.Snapshots;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Infrastructure.Jira;
using NNA.Engineering.TeamFloor.Infrastructure.Options;

namespace NNA.Engineering.TeamFloor.Tests.Support;

/// <summary>
/// The reader end to end, in process: the real handler and Jira client against <see cref="FakeJira"/>
/// and a <see cref="MemorySnapshotStore"/>. The port of <c>ReaderCase</c> in <c>tests/test_reader.py</c>.
/// </summary>
public abstract class ReaderTestBase
{
    internal FakeJira Jira { get; } = new();

    internal RecordingDelay Delay { get; } = new();

    internal FakeTimeProvider Time { get; } = new(TestData.Now);

    internal FakeLogCollector Logs { get; } = new();

    internal RebuildTracker Tracker { get; } = new();

    /// <summary>What the reader has heard from the factories. A new one is a reader that has just started.</summary>
    internal FactoryRegistry Factories { get; set; } = new();

    internal JiraClient Client(JiraOptions? jira = null, int doneHideDays = 7)
        => new(
            new StubHttpClientFactory(Jira.Handler(), jira?.Site ?? TestData.Site),
            Options.Create(jira ?? Settings.Jira()),
            Settings.Snapshot(doneHideDays),
            Delay);

    internal RebuildSnapshotHandler Handler(MemorySnapshotStore store, JiraOptions? jira = null)
        => new(
            Client(jira),
            store,
            new SnapshotBuilder(),
            Tracker,
            Factories,
            Options.Create(new SnapshotOptions()),
            Time,
            new FakeLogger<RebuildSnapshotHandler>(Logs));

    internal Task<RebuildOutcome> RunAsync(MemorySnapshotStore store, DateTimeOffset? now = null, JiraOptions? jira = null)
    {
        Time.SetUtcNow(now ?? TestData.Now);
        return Handler(store, jira).RebuildAsync(new RebuildSnapshot(Time.GetUtcNow(), RebuildTrigger.Tick), CancellationToken.None);
    }

    /// <summary>A heartbeat, as the handler behind <c>POST /heartbeat</c> notes it.</summary>
    internal bool Beat(string factory, DateTimeOffset at, bool stopped = false)
        => Factories.Record(factory, new FactoryHeartbeat(at, stopped), TimeSpan.FromSeconds(new SnapshotOptions().OfflineAfterSeconds));

    internal static JsonObject Stored(MemorySnapshotStore store)
        => JsonNode.Parse(store.Data ?? throw new InvalidOperationException("nothing stored"))!.AsObject();

    internal string AllLogText()
        => string.Join("\n", Logs.GetSnapshot().Select(r => r.Message + " " + r.Exception));

    internal static string Text(MemorySnapshotStore store) => store.Data is null ? string.Empty : Encoding.UTF8.GetString(store.Data);
}
