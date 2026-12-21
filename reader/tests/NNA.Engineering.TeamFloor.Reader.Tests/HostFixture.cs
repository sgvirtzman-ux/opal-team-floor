using System.Text.Json;
using Alba;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Domain.Tickets;

namespace NNA.Engineering.TeamFloor.Reader.Tests;

internal static class Host
{
    public const string Key = "SENTINEL-DOORBELL-KEY-0123456789abcdef";
    public const string JiraToken = "SENTINEL-JIRA-TOKEN";

    public static Dictionary<string, string?> Settings() => new()
    {
        ["Jira:Site"] = "https://team.atlassian.net",
        ["Jira:Email"] = "reader@example.com",
        ["Jira:ApiToken"] = JiraToken,
        ["Jira:Projects"] = "PROJ",
        ["Jira:StageField"] = "Factory stage",
        ["SnapshotStore:Kind"] = "Blob",
        ["SnapshotStore:AccountUrl"] = "https://acct.blob.core.windows.net",
        ["SnapshotStore:Prefix"] = "abcdefgh-secret",
        ["Doorbell:Key"] = Key,
        ["Reader:SettleSeconds"] = "1",
    };

    /// <summary>The real app, with Jira and storage swapped for fakes.</summary>
    public static Task<IAlbaHost> Start(CountingTicketSource tickets, MemoryStore store, Dictionary<string, string?>? settings = null) =>
        AlbaHost.For<Program>(web =>
        {
            web.UseEnvironment("Testing");
            web.ConfigureTestServices(services =>
            {
                services.RemoveAll<ITicketSource>();
                services.AddSingleton<ITicketSource>(tickets);
                services.RemoveAll<ISnapshotStore>();
                services.AddSingleton<ISnapshotStore>(store);
            });
        })
        .WithConfiguration(settings ?? Settings())
        .StartAsync();

    /// <summary>Waits until <paramref name="done"/> holds, or fails after <paramref name="seconds"/>.</summary>
    public static async Task Until(Func<bool> done, double seconds = 10, string what = "the condition")
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!done())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException($"timed out waiting for {what}");
            }
            await Task.Delay(25);
        }
    }

    /// <summary>Waits until the number of reads has stopped changing for <paramref name="quietSeconds"/>.</summary>
    public static async Task Settled(CountingTicketSource tickets, double quietSeconds = 1.5)
    {
        var last = -1;
        var quietSince = DateTime.UtcNow;
        while (true)
        {
            if (tickets.Searches != last || tickets.Running > 0)
            {
                last = tickets.Searches;
                quietSince = DateTime.UtcNow;
            }
            else if ((DateTime.UtcNow - quietSince).TotalSeconds >= quietSeconds)
            {
                return;
            }
            await Task.Delay(25);
        }
    }
}

internal sealed class CountingTicketSource : ITicketSource
{
    private int _searches;
    private int _running;
    private int _mostAtOnce;

    public string Site => "https://team.atlassian.net";

    public int Searches => Volatile.Read(ref _searches);

    public int Running => Volatile.Read(ref _running);

    public int MostAtOnce => Volatile.Read(ref _mostAtOnce);

    /// <summary>When set, a search waits on it before answering.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>When set, the next search throws something the handler doesn't expect (a bug, say).</summary>
    public bool CrashNext { get; set; }

    public async Task<IReadOnlyList<TicketRecord>> SearchAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _searches);
        var now = Interlocked.Increment(ref _running);
        InterlockedMax(ref _mostAtOnce, now);
        try
        {
            if (Gate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }
            if (CrashNext)
            {
                CrashNext = false;
                throw new InvalidOperationException("a bug in a rebuild");
            }
            using var doc = JsonDocument.Parse("""{"format":1,"factory":"sam","job":"001-x","stage":"build"}""");
            return [new TicketRecord("PROJ-1", "a", "In Progress", doc.RootElement.Clone())];
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }
}

internal sealed class MemoryStore : ISnapshotStore
{
    private readonly Lock _lock = new();
    private TeamSnapshot? _snapshot;
    private int _version;

    public TeamSnapshot? Snapshot
    {
        get
        {
            lock (_lock)
            {
                return _snapshot;
            }
        }
    }

    public Task<StoredSnapshot?> GetAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(_snapshot is null ? null : new StoredSnapshot(_snapshot, $"v{_version}"));
        }
    }

    public Task<bool> TryPutAsync(TeamSnapshot snapshot, string? expectedVersion, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (expectedVersion != (_snapshot is null ? null : $"v{_version}"))
            {
                return Task.FromResult(false);
            }
            _snapshot = snapshot;
            _version++;
            return Task.FromResult(true);
        }
    }
}
