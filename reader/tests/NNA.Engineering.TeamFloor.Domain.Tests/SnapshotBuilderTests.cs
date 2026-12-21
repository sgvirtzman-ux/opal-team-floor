using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Domain.Tickets;

namespace NNA.Engineering.TeamFloor.Domain.Tests;

public class SnapshotBuilderTests
{
    private const string Site = "https://team.atlassian.net";
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 18, 0, 0, 500, TimeSpan.Zero);

    private static TicketRecord Ticket(string key, string? summary = "a", string? factory = "sam", string? job = "001-x", string stage = "build", string? status = "In Progress") =>
        new(key, summary, status, Json.Property(("factory", factory is null ? "null" : $"\"{factory}\""), ("job", job is null ? "null" : $"\"{job}\""), ("stage", $"\"{stage}\"")));

    [Fact]
    public void Jobs_are_sorted_by_factory_then_key_and_factories_by_name()
    {
        var snap = SnapshotBuilder.Build([Ticket("PROJ-2", factory: "sam"), Ticket("PROJ-1", factory: "sam"), Ticket("OPS-9", factory: "alex")], Site, Now);
        snap.Jobs.Select(j => (j.Factory, j.Key)).ShouldBe([("alex", "OPS-9"), ("sam", "PROJ-1"), ("sam", "PROJ-2")]);
        snap.Factories.Keys.ShouldBe(["alex", "sam"]);
        snap.Factories["sam"].ShouldBe(FactoryEntry.Unknown);
    }

    [Fact]
    public void A_snapshot_is_format_1_made_now_to_the_second_with_no_error()
    {
        var snap = SnapshotBuilder.Build([], Site, Now);
        (snap.Format, snap.GeneratedAt, snap.ReaderError).ShouldBe((1, new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero), null));
        snap.Skipped.ShouldBe(SkippedCounts.None);
    }

    [Fact]
    public void Each_job_links_to_its_ticket_and_keeps_its_status()
    {
        var job = SnapshotBuilder.Build([Ticket("PROJ-1", status: "Done")], Site, Now).Jobs.Single();
        (job.Key, job.Url, job.Status).ShouldBe(("PROJ-1", $"{Site}/browse/PROJ-1", "Done"));
    }

    [Fact]
    public void Two_factories_with_the_same_job_id_both_appear()
    {
        var snap = SnapshotBuilder.Build([Ticket("PROJ-1", factory: "sam", job: "001-x"), Ticket("PROJ-2", factory: "alex", job: "001-x")], Site, Now);
        snap.Jobs.Count.ShouldBe(2);
    }

    [Fact]
    public void Skipped_tickets_are_counted_by_why()
    {
        var snap = SnapshotBuilder.Build(
        [
            Ticket("PROJ-1"),
            new TicketRecord("PROJ-2", "future", "x", Json.Property(("format", "2"))),
            new TicketRecord("PROJ-3", "true", "x", Json.Property(("format", "true"))),
            new TicketRecord("PROJ-4", "none", "x", null),
            new TicketRecord("PROJ-5", "text", "x", Json.Parse("\"just text\"")),
            Ticket("PROJ-6", factory: null),
            Ticket("PROJ-7", factory: "<b>sam</b>"),
            Ticket("not-a-key"),
            Ticket("PROJ-8\n"),
            new TicketRecord(null, "no key", "x", Json.Property()),
        ], Site, Now);
        snap.Jobs.Select(j => j.Key).ShouldBe(["PROJ-1"]);
        snap.Skipped.ShouldBe(new SkippedCounts(UnknownFormat: 2, NoProperty: 2, Invalid: 5));
    }

    [Fact]
    public void A_summary_has_its_whitespace_collapsed_and_is_cut_to_300()
    {
        SnapshotBuilder.CleanSummary("  First   thing\n\tsecond  ").ShouldBe("First thing second");
        SnapshotBuilder.CleanSummary(null).ShouldBe("");
        SnapshotBuilder.CleanSummary(new string('x', 1000) + "\n\ttail").Length.ShouldBe(300);
    }

    [Fact]
    public void Cutting_never_splits_a_surrogate_pair()
    {
        var summary = SnapshotBuilder.CleanSummary(string.Concat(Enumerable.Repeat("😀", 400)));
        summary.EnumerateRunes().Count().ShouldBe(300);
        char.IsHighSurrogate(summary[^1]).ShouldBeFalse();
    }

    [Fact]
    public void A_status_is_cut_to_60_and_a_missing_one_stays_missing()
    {
        SnapshotBuilder.Build([Ticket("PROJ-1", status: new string('S', 100))], Site, Now).Jobs.Single().Status!.Length.ShouldBe(60);
        SnapshotBuilder.Build([Ticket("PROJ-1", status: null)], Site, Now).Jobs.Single().Status.ShouldBeNull();
    }

    [Fact]
    public void The_same_tickets_build_the_same_snapshot()
    {
        TicketRecord[] tickets = [Ticket("PROJ-1"), Ticket("PROJ-2", factory: "alex")];
        SnapshotBuilder.Build(tickets, Site, Now).ShouldBe(SnapshotBuilder.Build(tickets, Site, Now));
    }
}
