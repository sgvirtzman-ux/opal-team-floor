using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Snapshots.RebuildSnapshot;

/// <summary>What the rebuild writes about each factory, from its heartbeats (#6).</summary>
public sealed class FactoryLivenessTests : ReaderTestBase
{
    private static readonly DateTimeOffset Now = TestData.Now;

    public FactoryLivenessTests()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop("alex"));
        Jira.Add("PROJ-2", "b", TestData.Prop("sam"));
    }

    [Fact]
    public async Task A_factory_that_stops_heartbeating_goes_offline_after_three_minutes_and_only_it_does()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now);
        Beat("sam", Now);

        await RunAsync(store, Now.AddSeconds(60));
        Assert.Equal((true, true), (Online(store, "alex"), Online(store, "sam")));

        Beat("sam", Now.AddSeconds(120));                // sam goes on; alex has died
        await RunAsync(store, Now.AddSeconds(180));
        Assert.Equal((true, true), (Online(store, "alex"), Online(store, "sam")));  // three minutes exactly: not yet

        Beat("sam", Now.AddSeconds(180));
        await RunAsync(store, Now.AddSeconds(181));
        Assert.Equal((false, true), (Online(store, "alex"), Online(store, "sam")));
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"last_seen":"2026-12-20T18:00:00Z","online":false,"color":null,"stopped":false}"""),
            Stored(store)["factories"]!["alex"]));
    }

    [Fact]
    public async Task A_factory_that_comes_back_is_online_again()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now);
        await RunAsync(store, Now.AddMinutes(10));
        Assert.False(Online(store, "alex"));

        Assert.True(Beat("alex", Now.AddMinutes(11)));  // news: it asks for a rebuild
        await RunAsync(store, Now.AddMinutes(11));

        Assert.True(Online(store, "alex"));
        Assert.Equal("2026-12-20T18:11:00Z", (string)Stored(store)["factories"]!["alex"]!["last_seen"]!);
    }

    [Fact]
    public async Task A_clean_stop_is_offline_at_once_and_says_stopped()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now);
        Beat("alex", Now.AddSeconds(30), stopped: true);

        await RunAsync(store, Now.AddSeconds(30));

        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"last_seen":"2026-12-20T18:00:30Z","online":false,"color":null,"stopped":true}"""),
            Stored(store)["factories"]!["alex"]));
        Assert.Null(Online(store, "sam"));  // never heard from: unknown
    }

    [Fact]
    public async Task A_factory_that_dies_while_jira_is_down_still_goes_offline()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now);
        Beat("sam", Now);
        await RunAsync(store, Now);
        Jira.FailWith(500, times: 20);

        Beat("sam", Now.AddMinutes(4));
        Assert.Equal(RebuildOutcome.JiraFailed, await RunAsync(store, Now.AddMinutes(4)));

        Assert.Equal((false, true), (Online(store, "alex"), Online(store, "sam")));
        Assert.Equal(2, Stored(store)["jobs"]!.AsArray().Count);  // the last jobs stand, as before
    }

    [Fact]
    public async Task A_reader_that_has_just_started_learns_who_was_last_seen_from_the_stored_snapshot()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now);
        Beat("sam", Now, stopped: true);
        await RunAsync(store, Now);

        Factories = new FactoryRegistry();  // a restart: nothing in memory
        await RunAsync(store, Now.AddSeconds(60));
        Assert.Equal((true, false), (Online(store, "alex"), Online(store, "sam")));
        Assert.True((bool)Stored(store)["factories"]!["sam"]!["stopped"]!);

        await RunAsync(store, Now.AddMinutes(5));  // and alex never spoke again
        Assert.False(Online(store, "alex"));
        Assert.Equal("2026-12-20T18:00:00Z", (string)Stored(store)["factories"]!["alex"]!["last_seen"]!);
    }

    [Fact]
    public async Task What_was_heard_here_wins_over_an_older_stored_snapshot()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now, stopped: true);
        await RunAsync(store, Now);

        Beat("alex", Now.AddSeconds(30));  // started again; the stored snapshot still says stopped
        await RunAsync(store, Now.AddSeconds(30));

        Assert.True(Online(store, "alex"));
        Assert.False((bool)Stored(store)["factories"]!["alex"]!["stopped"]!);
    }

    [Fact]
    public async Task Liveness_that_has_not_changed_does_not_make_the_reader_write()
    {
        var store = new MemorySnapshotStore();
        Beat("alex", Now.AddMilliseconds(400), stopped: true);

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store, Now));
        Assert.Equal(RebuildOutcome.Unchanged, await RunAsync(store, Now.AddSeconds(20)));

        Beat("sam", Now.AddSeconds(25));
        Assert.Equal(RebuildOutcome.Written, await RunAsync(store, Now.AddSeconds(25)));  // a change in who is online is a change
    }

    [Fact]
    public async Task A_stored_last_seen_that_is_not_a_time_is_forgotten_and_stops_nothing()
    {
        var junk = """{"format":1,"generated_at":"2026-12-20T17:00:00Z","reader_error":null,"factories":{"alex":{"last_seen":"soon","online":true},"sam":null,"kim":{"last_seen":7}},"jobs":[],"skipped":{"unknown_format":0,"no_property":0,"invalid":0}}""";
        var store = new MemorySnapshotStore(System.Text.Encoding.UTF8.GetBytes(junk));

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store, Now));

        Assert.Empty(Factories.All());
        Assert.Null(Online(store, "alex"));
        Assert.Null(Stored(store)["factories"]!["alex"]!["last_seen"]);
    }

    [Fact]
    public async Task A_factory_with_no_job_on_the_floor_is_not_listed_however_alive()
    {
        var store = new MemorySnapshotStore();
        Beat("kim", Now);

        await RunAsync(store, Now);

        Assert.Equal(["alex", "sam"], Stored(store)["factories"]!.AsObject().Select(f => f.Key));
    }

    private static bool? Online(MemorySnapshotStore store, string factory)
        => (bool?)Stored(store)["factories"]![factory]!["online"];
}
