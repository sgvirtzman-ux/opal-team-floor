using System.Text.Json;
using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Application.Snapshots;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Snapshots;

/// <summary>The snapshot's shape and contents. Ported from <c>TheSnapshot</c>.</summary>
public sealed class SnapshotBuilderTests : ReaderTestBase
{
    [Fact]
    public async Task Several_factories_come_out_in_the_documented_shape()
    {
        Jira.Add("PROJ-2", "Second thing", TestData.Prop("sam", "002-second", "review", ("gate", "PASS"), ("reviews", new JsonObject { ["code"] = "pending" })));
        Jira.Add("PROJ-1", "First   thing\n", TestData.Prop("sam", "001-first", "merged", ("ended", "2026-12-20T17:30:00Z")), status: "Done");
        Jira.Add("OPS-9", "Alex's job", TestData.Prop("alex", "001-first", "needs-human", ("cause", "rounds-exhausted"), ("repo", "web")));
        var store = new MemorySnapshotStore();

        Assert.Equal(RebuildOutcome.Written, await RunAsync(store));

        var snap = Stored(store);
        string[] keys = ["format", "generated_at", "reader_error", "factories", "jobs", "skipped"];
        Assert.Equal(keys.Order(), snap.Select(p => p.Key).Order());
        Assert.Equal(1, (int)snap["format"]!);
        Assert.Equal("2026-12-20T18:00:00Z", (string)snap["generated_at"]!);
        Assert.Null(snap["reader_error"]);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"alex":{"last_seen":null,"online":null,"color":null,"stopped":false},"sam":{"last_seen":null,"online":null,"color":null,"stopped":false}}"""),
            snap["factories"]));
        var jobs = snap["jobs"]!.AsArray();
        Assert.Equal(["alex OPS-9", "sam PROJ-1", "sam PROJ-2"], jobs.Select(j => $"{j!["factory"]} {j["key"]}"));
        var first = jobs[1]!;
        Assert.Equal(("First thing", "Done", TestData.Site + "/browse/PROJ-1"), ((string)first["summary"]!, (string)first["status"]!, (string)first["url"]!));
        Assert.Equal(SnapshotBuilder.JobFields.Order(), first["job"]!.AsObject().Select(p => p.Key).Order());
        Assert.Equal("rounds-exhausted", (string)jobs[0]!["job"]!["cause"]!);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"unknown_format":0,"no_property":0,"invalid":0}"""), snap["skipped"]));
    }

    [Fact]
    public async Task Two_factories_with_the_same_job_id_both_appear()
    {
        Jira.Add("PROJ-1", "a", TestData.Prop("sam", "001-x"));
        Jira.Add("PROJ-2", "b", TestData.Prop("alex", "001-x"));
        var store = new MemorySnapshotStore();

        await RunAsync(store);

        Assert.Equal(2, Stored(store)["jobs"]!.AsArray().Count);
    }

    [Fact]
    public async Task Unknown_formats_and_missing_and_broken_properties_are_skipped_and_counted()
    {
        Jira.Add("PROJ-1", "fine", TestData.Prop());
        Jira.Add("PROJ-2", "from the future", TestData.Prop(extra: ("format", 2)));
        Jira.Add("PROJ-3", "format true is not format 1", TestData.Prop(extra: ("format", true)));
        Jira.Add("PROJ-4", "no property at all");
        Jira.Add("PROJ-5", "a property that is a string", JsonValue.Create("just text"));
        Jira.Add("PROJ-6", "no stage", TestData.Prop(stage: null));
        Jira.Add("PROJ-7", "a factory name that is markup", TestData.Prop(factory: "<b>sam</b>"));
        var store = new MemorySnapshotStore();

        await RunAsync(store);

        var snap = Stored(store);
        Assert.Equal(["PROJ-1"], snap["jobs"]!.AsArray().Select(j => (string)j!["key"]!));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"unknown_format":2,"no_property":2,"invalid":2}"""), snap["skipped"]));
    }

    [Fact]
    public void The_sample_fixture_is_what_the_reader_writes()
    {
        var fixture = JsonNode.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot(), "fixtures", "team-snapshot.json")))!.AsObject();
        var tickets = fixture["jobs"]!.AsArray().Select(j => new FactoryTicket(
            (string?)j!["key"],
            (string?)j["summary"],
            (string?)j["status"],
            JsonSerializer.Deserialize<JsonElement>(j["job"]!.ToJsonString()))).ToList();

        var built = new SnapshotBuilder().Build(tickets, "https://example.atlassian.net", DateTimeOffset.Parse((string)fixture["generated_at"]!, System.Globalization.CultureInfo.InvariantCulture));

        var written = JsonNode.Parse(SnapshotJson.Encode(built));
        Assert.True(JsonNode.DeepEquals(fixture, written), $"expected {fixture.ToJsonString()}\nbut got  {written!.ToJsonString()}");
    }
}
