using System.Text.Json;
using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Domain.Tickets;
using NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

namespace NNA.Engineering.TeamFloor.Infrastructure.Tests;

public class SnapshotJsonTests
{
    private static (TicketRecord[] Tickets, string Site, DateTimeOffset Now) ParityTickets()
    {
        var doc = JsonNode.Parse(File.ReadAllText(Repo.Fixture("reader-parity/tickets.json")))!;
        var tickets = doc["tickets"]!.AsArray().Select(t => new TicketRecord(
            (string?)t!["key"], (string?)t["summary"], (string?)t["status"],
            t["property"] is { } p ? JsonDocument.Parse(p.ToJsonString()).RootElement.Clone() : null)).ToArray();
        return (tickets, (string)doc["site"]!, DateTimeOffset.Parse((string)doc["now"]!, System.Globalization.CultureInfo.InvariantCulture));
    }

    private static void ShouldBeJsonEqual(byte[] actual, string expectedPath)
    {
        var a = JsonNode.Parse(actual);
        var e = JsonNode.Parse(File.ReadAllText(expectedPath));
        JsonEq.Equal(a, e).ShouldBeTrue(JsonEq.FirstDifference(a, e));
    }

    [Fact]
    public void The_parity_tickets_build_exactly_the_snapshot_the_Python_reader_built()
    {
        var (tickets, site, now) = ParityTickets();
        ShouldBeJsonEqual(SnapshotJson.Write(SnapshotBuilder.Build(tickets, site, now)), Repo.Fixture("reader-parity/expected-snapshot.json"));
    }

    [Fact]
    public void The_sample_team_snapshot_is_what_the_builder_makes_from_its_own_tickets()
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.Fixture("team-snapshot.json")))!;
        var tickets = sample["jobs"]!.AsArray().Select(j => new TicketRecord(
            (string?)j!["key"], (string?)j["summary"], (string?)j["status"], JsonDocument.Parse(j["job"]!.ToJsonString()).RootElement.Clone()));
        var now = DateTimeOffset.Parse((string)sample["generated_at"]!, System.Globalization.CultureInfo.InvariantCulture);
        ShouldBeJsonEqual(SnapshotJson.Write(SnapshotBuilder.Build(tickets, "https://example.atlassian.net", now)), Repo.Fixture("team-snapshot.json"));
    }

    [Fact]
    public void A_snapshot_survives_a_round_trip()
    {
        var (tickets, site, now) = ParityTickets();
        var snapshot = SnapshotBuilder.Build(tickets, site, now).WithReaderError("rate limited", now.AddMinutes(1));
        SnapshotJson.TryRead(SnapshotJson.Write(snapshot)).ShouldBe(snapshot);
    }

    [Fact]
    public void Names_are_snake_case_and_times_are_to_the_second_in_utc()
    {
        var snapshot = TeamSnapshot.Empty(new DateTimeOffset(2026, 12, 20, 19, 0, 0, 999, TimeSpan.FromHours(1))).WithReaderError("x", DateTimeOffset.UnixEpoch);
        var json = JsonNode.Parse(SnapshotJson.Write(snapshot))!.AsObject();
        json.Select(p => p.Key).ShouldBe(["format", "generated_at", "reader_error", "factories", "jobs", "skipped"], ignoreOrder: true);
        ((string)json["generated_at"]!).ShouldBe("1970-01-01T00:00:00Z");
        json["skipped"]!.AsObject().Select(p => p.Key).ShouldBe(["unknown_format", "no_property", "invalid"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("<html>not json</html>")]
    [InlineData("{\"format\": 99}")]
    [InlineData("[]")]
    [InlineData("{\"format\": 1, \"generated_at\": \"yesterday\"}")]
    [InlineData("")]
    public void Anything_that_isnt_a_format_1_snapshot_reads_as_nothing(string text) =>
        SnapshotJson.TryRead(System.Text.Encoding.UTF8.GetBytes(text)).ShouldBeNull();
}
