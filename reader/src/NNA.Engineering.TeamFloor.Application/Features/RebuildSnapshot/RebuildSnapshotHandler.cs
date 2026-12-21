using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;

/// <summary>
/// Reads the tickets, builds the snapshot and stores it when it should be stored. The bus runs one of
/// these at a time, so rebuilds never overlap. Returns how it ended, as an event for the bus to pass on.
/// </summary>
public sealed partial class RebuildSnapshotHandler(
    ITicketSource tickets,
    ISnapshotStore store,
    IRebuildLedger ledger,
    TimeProvider clock,
    IOptions<ReaderOptions> options,
    ILogger<RebuildSnapshotHandler> logger)
{
    public async Task<RebuildFinished> Handle(RebuildSnapshot command, CancellationToken cancellationToken)
    {
        // Coalesce: a read that started after this was asked for has already seen whatever rang it.
        if (ledger.LastReadStartedAt is { } lastRead && command.RequestedAt < lastRead)
        {
            return new RebuildSkipped(command);
        }
        ledger.ReadStarted(clock.GetUtcNow());

        TeamSnapshot fresh;
        StoredSnapshot? stored;
        try
        {
            var found = await tickets.SearchAsync(cancellationToken);
            fresh = SnapshotBuilder.Build(found, tickets.Site, clock.GetUtcNow());
            stored = await store.GetAsync(cancellationToken);
        }
        catch (TicketSourceUnavailableException error)
        {
            return await KeepTheLastSnapshot(command, error.Kind, cancellationToken);
        }

        var now = clock.GetUtcNow();
        if (!WritePolicy.ShouldWrite(fresh, stored?.Snapshot, now, TimeSpan.FromSeconds(options.Value.HeartbeatSeconds)))
        {
            ledger.Record(new(RebuildOutcome.Unchanged, now, false, fresh.Jobs.Count, fresh.Factories.Count, null, null));
            return new SnapshotUnchanged(command, Conflict: false);
        }
        if (!await store.TryPutAsync(fresh, stored?.Version, cancellationToken))
        {
            LogConflict(logger);
            ledger.Record(new(RebuildOutcome.Unchanged, now, false, fresh.Jobs.Count, fresh.Factories.Count, null, null));
            return new SnapshotUnchanged(command, Conflict: true);
        }
        ledger.Record(new(RebuildOutcome.Written, now, true, fresh.Jobs.Count, fresh.Factories.Count, null, null));
        return new SnapshotWritten(command, fresh.Jobs.Count, fresh.Factories.Count, fresh.Skipped);
    }

    // The last good snapshot stays up, marked with what went wrong and since when.
    private async Task<RebuildFinished> KeepTheLastSnapshot(RebuildSnapshot command, string kind, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var stored = await store.GetAsync(cancellationToken);
        var marked = (stored?.Snapshot ?? TeamSnapshot.Empty(now)).WithReaderError(kind, now);
        var wrote = await store.TryPutAsync(marked, stored?.Version, cancellationToken);
        if (!wrote)
        {
            LogConflict(logger);
        }
        var since = marked.ReaderError!.At;
        ledger.Record(new(RebuildOutcome.TicketSourceFailed, now, wrote, marked.Jobs.Count, marked.Factories.Count, kind, since));
        return new TicketSourceFailed(command, kind, since);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Another writer stored a snapshot first; leaving theirs, the next tick settles it")]
    private static partial void LogConflict(ILogger logger);
}
