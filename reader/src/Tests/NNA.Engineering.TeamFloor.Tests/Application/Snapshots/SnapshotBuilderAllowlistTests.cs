using System.Text.Json;
using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Application.Snapshots;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Snapshots;

/// <summary>The allowlist: nothing but the listed fields, in the listed shapes, gets out. Ported from <c>NothingElseGetsOut</c>.</summary>
public sealed class SnapshotBuilderAllowlistTests : ReaderTestBase
{
    private const string Sentinel = FakeJira.Sentinel;

    [Fact]
    public async Task Ticket_text_and_unlisted_or_misshapen_property_values_never_reach_the_snapshot()
    {
        var nasty = TestData.Prop(
            stage: "build",
            extra:
            [
                // unlisted keys
                ("spec", $"{Sentinel} spec"), ("decision_text", $"{Sentinel} decision"), ("worktree", $"/home/{Sentinel}/repo"),

                // wrong shapes
                ("cause", $"{Sentinel} free text cause"), ("repo", $"{Sentinel} repo with spaces"), ("kind", Sentinel),
                ("risk", Sentinel), ("gate", Sentinel), ("updated", Sentinel), ("started", $"<{Sentinel}>"),
                ("reviews", new JsonObject { ["code"] = $"{Sentinel} review body", [$"{Sentinel} key"] = "PASS", ["ux"] = "PASS" }),
                ("surfaces", new JsonArray("ui", $"{Sentinel} surface")), ("pr_url", $"javascript:alert('{Sentinel}')"),
                ("round", Sentinel), ("cost_usd", Sentinel),
            ]);
        Jira.Add("PROJ-1", "a summary", nasty);
        var store = new MemorySnapshotStore();

        await RunAsync(store);

        Assert.DoesNotContain(Sentinel, Text(store), StringComparison.Ordinal);
        var job = Stored(store)["jobs"]![0]!["job"]!;
        Assert.True(JsonNode.DeepEquals(new JsonObject { ["ux"] = "PASS" }, job["reviews"]));
        Assert.True(JsonNode.DeepEquals(new JsonArray("ui"), job["surfaces"]));
        Assert.Null(job["pr_url"]);
        Assert.Null(job["cause"]);
        Assert.Null(job["round"]);
    }

    [Theory]
    [InlineData("https://github.com/o/r/pull/1", true)]
    [InlineData("http://github.com/o/r/pull/1", false)]
    [InlineData("https://x/\"onmouseover=", false)]
    [InlineData("data:text/html,x", false)]
    [InlineData("https://github.com/o/r/pull/1\n", false)]
    public void A_pr_link_must_be_https(string url, bool kept)
    {
        var job = Build(TestData.Prop(extra: ("pr_url", url))).Jobs.Single().Job;

        Assert.Equal(kept ? url : null, job.PrUrl);
    }

    [Fact]
    public async Task A_long_summary_is_cut_and_its_whitespace_collapsed()
    {
        Jira.Add("PROJ-1", new string('x', 1000) + "\n\ttail", TestData.Prop());
        var store = new MemorySnapshotStore();

        await RunAsync(store);

        Assert.Equal(SnapshotBuilder.SummaryLimit, ((string)Stored(store)["jobs"]![0]!["summary"]!).Length);
    }

    [Fact]
    public void A_cut_never_splits_a_character()
    {
        var summary = new string('x', 299) + "😀😀";

        var cut = Build(TestData.Prop(), summary).Jobs.Single().Summary;

        Assert.Equal(new string('x', 299) + "😀", cut);
    }

    [Fact]
    public void Numbers_must_be_numbers_and_counts_whole()
    {
        var job = Build(TestData.Prop(extra: [("round", 1.5), ("round_limit", true), ("cost_usd", -1), ("tokens", 12345)])).Jobs.Single().Job;

        Assert.Equal((null, null, null, 12345d), (job.Round, job.RoundLimit, job.CostUsd, job.Tokens));
    }

    private static Domain.Snapshots.TeamSnapshot Build(JsonObject property, string summary = "a")
        => new SnapshotBuilder().Build(
            [new FactoryTicket("PROJ-1", summary, "In Progress", JsonSerializer.Deserialize<JsonElement>(property.ToJsonString()))],
            TestData.Site,
            TestData.Now);
}
