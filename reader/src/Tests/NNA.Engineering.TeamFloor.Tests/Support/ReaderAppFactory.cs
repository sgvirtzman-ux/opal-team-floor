using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;

namespace NNA.Engineering.TeamFloor.Tests.Support;

/// <summary>The whole app, Wolverine and all, with a fake Jira and an in-memory store.</summary>
/// <param name="overrides">Settings to change.</param>
/// <param name="fakeJira">False to keep the app's own Jira client, pointed at <c>Jira:Site</c>.</param>
internal sealed class ReaderAppFactory(Dictionary<string, string?>? overrides = null, bool fakeJira = true) : WebApplicationFactory<Program>
{
    public const string DoorbellKey = "test-doorbell-key-0123456789";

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
            return [];
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }
}
