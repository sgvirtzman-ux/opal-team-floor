using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Infrastructure.Jira;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Infrastructure.Jira;

/// <summary>The search: what is asked for, every page, and waiting out Jira. Ported from <c>TheSearch</c> and <c>NothingElseGetsOut</c>.</summary>
public sealed class JiraClientTests : ReaderTestBase
{
    [Fact]
    public async Task Only_two_fields_and_one_property_are_asked_for()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());

        await RunAsync(new MemorySnapshotStore());

        var body = Jira.Requests[0];
        Assert.Equal(["summary", "status"], body["fields"]!.AsArray().Select(f => (string)f!));
        Assert.Equal(["opal.factory.job"], body["properties"]!.AsArray().Select(f => (string)f!));
    }

    [Fact]
    public void The_jql_names_the_projects_the_field_and_how_long_done_jobs_stay()
    {
        Assert.Equal(
            "project in (PROJ, OPS) AND \"Factory stage\" is not EMPTY AND (statusCategory != Done OR updated >= -3d) ORDER BY key ASC",
            JiraQuery.For(Settings.Jira(), doneHideDays: 3));
        Assert.Contains("AND cf[10042] is not EMPTY", JiraQuery.For(Settings.Jira(stageField: "cf[10042]"), 7), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_search_sends_the_jql()
    {
        await Client(doneHideDays: 3).SearchAsync(CancellationToken.None);

        Assert.Equal(JiraQuery.For(Settings.Jira(), 3), (string)Jira.Requests[0]["jql"]!);
    }

    [Fact]
    public async Task Every_page_is_read()
    {
        for (var n = 1; n <= 250; n++)
        {
            Jira.Add($"PROJ-{n}", $"job {n}", TestData.Prop(job: $"{n:000}-job"));
        }

        var store = new MemorySnapshotStore();
        await RunAsync(store);

        Assert.Equal(250, Stored(store)["jobs"]!.AsArray().Count);
        Assert.Equal([null, "100", "200"], Jira.Requests.Select(r => (string?)r["nextPageToken"]));
    }

    [Fact]
    public async Task A_rate_limit_is_waited_out_as_long_as_jira_says()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop());
        Jira.FailWith(429, headers: new() { ["Retry-After"] = "7" });
        Jira.FailWith(503);

        Assert.Equal(RebuildOutcome.Written, await RunAsync(new MemorySnapshotStore()));
        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(2)], Delay.Waits);
    }

    [Fact]
    public async Task A_wait_jira_asks_for_is_capped()
    {
        Jira.FailWith(429, headers: new() { ["Retry-After"] = "86400" });

        await RunAsync(new MemorySnapshotStore());

        Assert.Equal([TimeSpan.FromSeconds(30)], Delay.Waits);
    }

    [Fact]
    public async Task Retries_stop_after_three_and_say_why()
    {
        Jira.FailWith(503, times: 10);

        var error = await Assert.ThrowsAsync<JiraReadException>(() => Client().SearchAsync(CancellationToken.None));

        Assert.Equal(4, Jira.Requests.Count);
        Assert.Equal((503, "Jira answered with an error"), (error.Status, error.Kind));
    }

    [Fact]
    public async Task A_search_that_never_ends_is_cut_off()
    {
        Jira.PageSize = 1;
        for (var n = 1; n <= JiraClient.MaxPages + 1; n++)
        {
            Jira.Add($"PROJ-{n}", "x", TestData.Prop());
        }

        var error = await Assert.ThrowsAsync<JiraReadException>(() => Client().SearchAsync(CancellationToken.None));

        Assert.Contains("more tickets", error.Kind, StringComparison.Ordinal);
    }
}
