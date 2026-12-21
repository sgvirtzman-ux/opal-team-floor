using System.Text.Json;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Domain.Tickets;

namespace NNA.Engineering.TeamFloor.Application.Tests;

internal sealed class FakeTicketSource : ITicketSource
{
    public string Site => "https://team.atlassian.net";

    public List<TicketRecord> Tickets { get; } = [];

    /// <summary>Thrown by the next searches, one each, before it behaves again.</summary>
    public Queue<Exception> Failures { get; } = new();

    public int Searches { get; private set; }

    public Func<Task>? DuringSearch { get; set; }

    public async Task<IReadOnlyList<TicketRecord>> SearchAsync(CancellationToken cancellationToken)
    {
        Searches++;
        if (DuringSearch is { } during)
        {
            await during();
        }
        if (Failures.TryDequeue(out var failure))
        {
            throw failure;
        }
        return Tickets.ToList();
    }

    public void Add(string key, string stage = "build", string factory = "sam", string job = "001-x")
    {
        using var doc = JsonDocument.Parse($$"""
            {"format":1,"factory":"{{factory}}","job":"{{job}}","stage":"{{stage}}","updated":"2026-12-20T17:59:00Z"}
            """);
        Tickets.Add(new TicketRecord(key, "a summary", "In Progress", doc.RootElement.Clone()));
    }

    public void SetStage(string key, string stage)
    {
        var i = Tickets.FindIndex(t => t.Key == key);
        var job = Tickets[i].Property!.Value;
        using var doc = JsonDocument.Parse(job.GetRawText().Replace($"\"stage\":\"{job.GetProperty("stage").GetString()}\"", $"\"stage\":\"{stage}\"", StringComparison.Ordinal));
        Tickets[i] = Tickets[i] with { Property = doc.RootElement.Clone() };
    }
}

internal sealed class FakeSnapshotStore : ISnapshotStore
{
    private int _version;

    public TeamSnapshot? Snapshot { get; private set; }

    public string? Version { get; private set; }

    /// <summary>Set to store something this reader can't use (a foreign or broken file).</summary>
    public void StoreUnreadable()
    {
        Snapshot = null;
        Version = $"v{++_version}";
    }

    public List<TeamSnapshot> Puts { get; } = [];

    /// <summary>Another writer slips in before the next conditional write.</summary>
    public bool ConflictNext { get; set; }

    public Task<StoredSnapshot?> GetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Version is null ? null : new StoredSnapshot(Snapshot, Version));

    public Task<bool> TryPutAsync(TeamSnapshot snapshot, string? expectedVersion, CancellationToken cancellationToken)
    {
        if (ConflictNext)
        {
            ConflictNext = false;
            Version = $"v{++_version}";
            return Task.FromResult(false);
        }
        if (expectedVersion != Version)
        {
            return Task.FromResult(false);
        }
        Snapshot = snapshot;
        Version = $"v{++_version}";
        Puts.Add(snapshot);
        return Task.FromResult(true);
    }
}

internal sealed class FakeLedger : IRebuildLedger
{
    public DateTimeOffset? LastReadStartedAt { get; private set; }

    public List<RebuildRecord> Records { get; } = [];

    public void ReadStarted(DateTimeOffset at) => LastReadStartedAt = at;

    public void Record(RebuildRecord record) => Records.Add(record);

    public LedgerState Current => new(Records.LastOrDefault(), Records.LastOrDefault(r => r.Wrote)?.At);
}
