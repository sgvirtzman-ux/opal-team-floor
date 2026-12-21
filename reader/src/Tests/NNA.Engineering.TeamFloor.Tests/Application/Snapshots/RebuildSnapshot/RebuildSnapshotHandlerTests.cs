using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Snapshots.RebuildSnapshot;

/// <summary>When Jira fails, and when the reader writes. Ported from <c>WhenJiraFails</c> and <c>WhenItWrites</c>.</summary>
public sealed class RebuildSnapshotHandlerTests : ReaderTestBase
{
    // When Jira fails

    [Fact]
    public async Task The_last_snapshot_stands_marked_with_what_went_wrong_and_since_when()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore();
        await RunAsync(store);
        var good = Stored(store);
        Jira.FailWith(500, times: 20);

        Assert.Equal(RebuildOutcome.JiraFailed, await RunAsync(store, TestData.Now.AddMinutes(1)));
        Assert.Equal(RebuildOutcome.JiraFailed, await RunAsync(store, TestData.Now.AddMinutes(2)));

        var bad = Stored(store);
        Assert.True(JsonNode.DeepEquals(good["jobs"], bad["jobs"]));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"at":"2026-12-20T18:01:00Z","kind":"Jira answered with an error"}"""), bad["reader_error"]));
        Assert.Equal("2026-12-20T18:02:00Z", (string)bad["generated_at"]!);  // still fresh: the reader is alive, Jira isn't
    }

    [Fact]
    public async Task It_clears_when_jira_is_back()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore();
        Jira.FailWith(500);  // a plain 500 isn't retried: the next tick tries again

        Assert.Equal(RebuildOutcome.JiraFailed, await RunAsync(store));
        Assert.Single(Jira.Requests);
        Assert.Empty(Delay.Waits);
        Assert.Empty(Stored(store)["jobs"]!.AsArray());  // nothing to stand on yet: an empty floor that says why

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store, TestData.Now.AddMinutes(1)));
        Assert.Null(Stored(store)["reader_error"]);
    }

    [Fact]
    public async Task Bad_credentials_and_a_dead_site_say_so_plainly()
    {
        var store = new MemorySnapshotStore();

        await RunAsync(store, jira: Settings.Jira(token: "wrong"));
        Assert.Contains("not signed in", (string)Stored(store)["reader_error"]!["kind"]!, StringComparison.Ordinal);

        Jira.Down = true;
        await RunAsync(store, TestData.Now.AddMinutes(1));
        Assert.Equal("Jira could not be reached", (string)Stored(store)["reader_error"]!["kind"]!);
    }

    [Fact]
    public async Task The_token_and_jiras_error_text_reach_no_log_error_or_snapshot()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore();
        Jira.FailWith(500);
        await RunAsync(store);
        Jira.FailWith(403);
        await RunAsync(store, TestData.Now.AddMinutes(1));
        Jira.FailWith(400);

        var error = await Assert.ThrowsAsync<JiraReadException>(() => Client().SearchAsync(CancellationToken.None));

        var text = error.ToString() + error.InnerException + AllLogText() + Text(store);
        Assert.NotEmpty(AllLogText());
        foreach (var secret in new[] { TestData.Token, FakeJira.Sentinel, "Basic " })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }

    // When it writes

    [Fact]
    public async Task An_unchanged_snapshot_is_not_written_again_until_the_heartbeat()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore();

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store));
        Assert.Equal(RebuildOutcome.Unchanged, await RunAsync(store, TestData.Now.AddSeconds(20)));
        Assert.Equal(RebuildOutcome.Unchanged, await RunAsync(store, TestData.Now.AddSeconds(49)));
        Assert.Single(store.Writes);
        Assert.Equal(RebuildOutcome.Written, await RunAsync(store, TestData.Now.AddSeconds(60)));  // the heartbeat
        Assert.Equal("2026-12-20T18:01:00Z", (string)Stored(store)["generated_at"]!);
    }

    [Fact]
    public async Task A_change_is_written_at_once()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop(stage: "build"));
        var store = new MemorySnapshotStore();
        await RunAsync(store);
        Jira.Issues[0]["properties"]!["opal.factory.job"]!["stage"] = "gate";

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store, TestData.Now.AddSeconds(3)));
        Assert.Equal("gate", (string)Stored(store)["jobs"]![0]!["job"]!["stage"]!);
    }

    [Theory]
    [InlineData("<html>not json</html>")]
    [InlineData("""{"format": 99}""")]
    [InlineData("""{"format": true}""")]
    [InlineData("[]")]
    public async Task Something_in_the_store_that_is_not_a_snapshot_is_replaced(string junk)
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore(System.Text.Encoding.UTF8.GetBytes(junk));

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store));
        Assert.Equal(1, (int)Stored(store)["format"]!);
    }

    [Fact]
    public async Task A_write_that_loses_to_a_newer_one_is_dropped()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore { SomeoneElseWritesFirst = true };

        Assert.Equal(RebuildOutcome.Conflict, await RunAsync(store));

        Assert.Equal("else", (string)Stored(store)["someone"]!);
        Assert.Empty(store.Writes);
        Assert.Contains(Logs.GetSnapshot(), r => r.Level == Microsoft.Extensions.Logging.LogLevel.Information && r.Message.Contains("newer one stands", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_store_failure_is_logged_by_kind_and_lets_the_message_go()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore { FailReads = true };

        Assert.Equal(RebuildOutcome.StoreFailed, await RunAsync(store));
        store.FailReads = false;
        store.FailWrites = true;
        Assert.Equal(RebuildOutcome.StoreFailed, await RunAsync(store, TestData.Now.AddMinutes(1)));

        var errors = Logs.GetSnapshot().Where(r => r.Level == Microsoft.Extensions.Logging.LogLevel.Error).Select(r => r.Message).ToList();
        Assert.Equal(2, errors.Count);
        Assert.Contains("AuthorizationPermissionMismatch", errors[0], StringComparison.Ordinal);
        Assert.Contains("ServerBusy", errors[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_an_earlier_read_covered_is_skipped()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        var store = new MemorySnapshotStore();
        await RunAsync(store);  // the read started at Now

        var stale = new NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot.RebuildSnapshot(TestData.Now.AddSeconds(-1), RebuildTrigger.Doorbell);
        Assert.Equal(RebuildOutcome.Covered, await Handler(store).RebuildAsync(stale, CancellationToken.None));
        Assert.Single(Jira.Requests);
    }
}
