using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;

namespace NNA.Engineering.TeamFloor.Tests.Support;

/// <summary>The whole app, Wolverine and all, with a fake Jira and an in-memory store.</summary>
/// <param name="overrides">Settings to change.</param>
/// <param name="fakeJira">False to keep the app's own Jira client, pointed at <c>Jira:Site</c>.</param>
internal sealed class ReaderAppFactory(Dictionary<string, string?>? overrides = null, bool fakeJira = true) : WebApplicationFactory<Program>
{
    public const string DoorbellKey = "test-doorbell-key-0123456789";
    public const string AlexKey = "SENTINEL-alex-key-0123456789";
    public const string SamKey = "SENTINEL-sam-key-9876543210";

    public CountingJira Jira { get; } = new();

    public MemorySnapshotStore Store { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Jira:Site"] = TestData.Site,
            ["Jira:Email"] = "reader@example.com",
            ["Jira:Token"] = TestData.Token,
            ["Jira:Projects"] = "PROJ,OPS",
            ["Jira:StageField"] = "Factory stage",
            ["Blob:AccountUrl"] = "https://acct.blob.core.windows.net",
            ["Blob:Prefix"] = "secret",
            ["Doorbell:Key"] = DoorbellKey,
            ["Doorbell:DelaySeconds"] = "0.3",
            ["Snapshot:TickSeconds"] = "3600",
            ["Factories:Keys:alex"] = AlexKey,
            ["Factories:Keys:sam"] = SamKey,
        };
        foreach (var (key, value) in overrides ?? [])
        {
            settings[key] = value;
        }

        builder.UseEnvironment("Testing");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureLogging(logging => logging.AddFakeLogging());
        builder.ConfigureTestServices(services =>
        {
            if (fakeJira)
            {
                services.RemoveAll<IJiraClient>();
                services.AddSingleton<IJiraClient>(Jira);
            }

            services.RemoveAll<ISnapshotStore>();
            services.AddSingleton<ISnapshotStore>(Store);
        });
    }

    public static HttpRequestMessage Ring(string? key = DoorbellKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/doorbell");
        if (key is not null)
        {
            request.Headers.Add("x-api-key", key);
        }

        return request;
    }

    /// <summary>A heartbeat as a factory would send it; <paramref name="body"/> replaces the usual one.</summary>
    public static HttpRequestMessage Beat(string factory = "alex", string? key = AlexKey, bool stopped = false, string? body = null)
    {
        body ??= new JsonObject { ["factory"] = factory, ["format"] = 1, ["at"] = "2026-12-20T18:00:00Z", ["stopped"] = stopped }.ToJsonString();
        var request = new HttpRequestMessage(HttpMethod.Post, "/heartbeat") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (key is not null)
        {
            request.Headers.Add("x-api-key", key);
        }

        return request;
    }

    /// <summary>What the stored snapshot says of a factory, or null while it says nothing.</summary>
    public JsonNode? Factory(string name)
        => Store.Data is { } data ? JsonNode.Parse(data)?["factories"]?[name] : null;

    public string AllLogText()
        => string.Join("\n", Services.GetFakeLogCollector().GetSnapshot().Select(r => r.Message + " " + r.Exception));

    public static async Task WaitUntilAsync(Func<bool> condition, string what, int seconds = 30)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("timed out waiting until " + what);
            }

            await Task.Delay(20);
        }
    }
}

/// <summary>A Jira that counts searches, notes how many run at once, and can be held or made to throw.</summary>
internal sealed class CountingJira : IJiraClient
{
    private int _calls;
    private int _running;
    private int _most;

    public string Site => TestData.Site;

    public int Calls => Volatile.Read(ref _calls);

    public int MostAtOnce => Volatile.Read(ref _most);

    /// <summary>When set, a search waits for it.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Exception? ThrowNext { get; set; }

    /// <summary>What every search finds.</summary>
    public IReadOnlyList<FactoryTicket> Tickets { get; set; } = [];

    /// <summary>One ticket with a job of this factory's.</summary>
    public static FactoryTicket Ticket(string key, string factory)
        => new(key, "a summary", "In Progress", JsonSerializer.SerializeToElement(TestData.Prop(factory)));

    public async Task<IReadOnlyList<FactoryTicket>> SearchAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        var now = Interlocked.Increment(ref _running);
        int most;
        while (now > (most = Volatile.Read(ref _most)) && Interlocked.CompareExchange(ref _most, now, most) != most)
        {
        }

        try
        {
            Entered.TrySetResult();
            if (ThrowNext is { } error)
            {
                ThrowNext = null;
                throw error;
            }

            await (Hold?.Task ?? Task.Delay(50, cancellationToken)).WaitAsync(cancellationToken);
            return Tickets;
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }
}
