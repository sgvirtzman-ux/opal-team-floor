using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Tests;

public class RebuildSnapshotHandlerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    private readonly FakeTicketSource _tickets = new();
    private readonly FakeSnapshotStore _store = new();
    private readonly FakeLedger _ledger = new();
    private readonly FakeTimeProvider _clock = new(T0);
    private readonly RebuildSnapshotHandler _handler;

    public RebuildSnapshotHandlerTests() =>
        _handler = new(_tickets, _store, _ledger, _clock, Options.Create(new ReaderOptions()), NullLogger<RebuildSnapshotHandler>.Instance);

    private Task<RebuildFinished> Rebuild(RebuildReason reason = RebuildReason.Tick) =>
        _handler.Handle(new RebuildSnapshot(_clock.GetUtcNow(), reason), TestContext.Current.CancellationToken);

    private void Later(int seconds) => _clock.Advance(TimeSpan.FromSeconds(seconds));

    [Fact]
    public async Task A_first_rebuild_writes_the_snapshot_and_says_what_it_holds()
    {
        _tickets.Add("PROJ-1");
        _tickets.Add("OPS-9", factory: "alex");
        var result = (await Rebuild()).ShouldBeOfType<SnapshotWritten>();
        (result.Jobs, result.Factories).ShouldBe((2, 2));
        _store.Snapshot!.Jobs.Select(j => j.Key).ShouldBe(["OPS-9", "PROJ-1"]);
        _store.Snapshot.GeneratedAt.ShouldBe(T0);
        _ledger.Current.Last!.Outcome.ShouldBe(RebuildOutcome.Written);
    }

    [Fact]
    public async Task An_unchanged_snapshot_is_not_written_again_until_the_heartbeat()
    {
        _tickets.Add("PROJ-1");
        await Rebuild();
        Later(20);
        (await Rebuild()).ShouldBeOfType<SnapshotUnchanged>().Conflict.ShouldBeFalse();
        Later(29);
        (await Rebuild()).ShouldBeOfType<SnapshotUnchanged>();
        _store.Puts.Count.ShouldBe(1);
        Later(11);
        (await Rebuild()).ShouldBeOfType<SnapshotWritten>();
        _store.Snapshot!.GeneratedAt.ShouldBe(T0.AddSeconds(60));
    }

    [Fact]
    public async Task A_change_is_written_at_once()
    {
        _tickets.Add("PROJ-1", stage: "build");
        await Rebuild();
        _tickets.SetStage("PROJ-1", "gate");
        Later(3);
        (await Rebuild()).ShouldBeOfType<SnapshotWritten>();
        _store.Snapshot!.Jobs.Single().Job.Stage.ShouldBe("gate");
    }

    [Fact]
    public async Task Something_stored_that_isnt_a_snapshot_is_replaced()
    {
        _tickets.Add("PROJ-1");
        _store.StoreUnreadable();
        (await Rebuild()).ShouldBeOfType<SnapshotWritten>();
        _store.Snapshot.ShouldNotBeNull();
    }

    [Fact]
    public async Task When_the_tickets_cant_be_read_the_last_snapshot_stands_marked_with_since_when()
    {
        _tickets.Add("PROJ-1");
        await Rebuild();
        var good = _store.Snapshot!;
        _tickets.Failures.Enqueue(new TicketSourceUnavailableException("Jira answered with an error", 500));
        _tickets.Failures.Enqueue(new TicketSourceUnavailableException("Jira could not be reached"));
        Later(60);
        (await Rebuild()).ShouldBeOfType<TicketSourceFailed>().Since.ShouldBe(T0.AddSeconds(60));
        Later(60);
        var second = (await Rebuild()).ShouldBeOfType<TicketSourceFailed>();
        second.Since.ShouldBe(T0.AddSeconds(60));
        var shown = _store.Snapshot!;
        shown.Jobs.ShouldBe(good.Jobs);
        shown.ReaderError.ShouldBe(new ReaderError(T0.AddSeconds(60), "Jira could not be reached"));
        shown.GeneratedAt.ShouldBe(T0.AddSeconds(120)); // still fresh: the reader is alive, the ticket source isn't
        _ledger.Current.Last!.ErrorKind.ShouldBe("Jira could not be reached");
    }

    [Fact]
    public async Task With_nothing_stored_a_failure_writes_an_empty_floor_that_says_why_and_recovery_clears_it()
    {
        _tickets.Add("PROJ-1");
        _tickets.Failures.Enqueue(new TicketSourceUnavailableException("rate limited", 429));
        (await Rebuild()).ShouldBeOfType<TicketSourceFailed>();
        _store.Snapshot!.Jobs.ShouldBeEmpty();
        _store.Snapshot.ReaderError!.Kind.ShouldBe("rate limited");
        Later(60);
        (await Rebuild()).ShouldBeOfType<SnapshotWritten>();
        _store.Snapshot!.ReaderError.ShouldBeNull();
        _store.Snapshot.Jobs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Other_failures_are_not_caught_here()
    {
        _tickets.Failures.Enqueue(new InvalidOperationException("a bug"));
        await Should.ThrowAsync<InvalidOperationException>(() => Rebuild());
    }

    [Fact]
    public async Task A_request_made_before_the_last_read_started_is_skipped_without_reading()
    {
        _tickets.Add("PROJ-1");
        var early = new RebuildSnapshot(_clock.GetUtcNow(), RebuildReason.Doorbell);
        Later(1);
        await Rebuild();
        (await _handler.Handle(early, TestContext.Current.CancellationToken)).ShouldBeOfType<RebuildSkipped>();
        _tickets.Searches.ShouldBe(1);
    }

    [Fact]
    public async Task A_request_made_during_a_read_is_read_again()
    {
        _tickets.Add("PROJ-1");
        RebuildSnapshot? rangDuringRead = null;
        _tickets.DuringSearch = () =>
        {
            Later(1);
            rangDuringRead ??= new RebuildSnapshot(_clock.GetUtcNow(), RebuildReason.Doorbell);
            return Task.CompletedTask;
        };
        await Rebuild();
        (await _handler.Handle(rangDuringRead!, TestContext.Current.CancellationToken)).ShouldNotBeOfType<RebuildSkipped>();
        _tickets.Searches.ShouldBe(2);
    }

    [Fact]
    public async Task The_read_is_marked_started_before_the_tickets_are_read()
    {
        DateTimeOffset? seen = null;
        _tickets.DuringSearch = () =>
        {
            seen = _ledger.LastReadStartedAt;
            return Task.CompletedTask;
        };
        await Rebuild();
        seen.ShouldBe(T0);
    }

    [Fact]
    public async Task Another_writer_getting_there_first_is_unchanged_not_an_error()
    {
        _tickets.Add("PROJ-1");
        _store.ConflictNext = true;
        (await Rebuild()).ShouldBeOfType<SnapshotUnchanged>().Conflict.ShouldBeTrue();
        _store.Puts.ShouldBeEmpty();
    }
}
