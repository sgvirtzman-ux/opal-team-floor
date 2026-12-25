using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Exceptions;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;

/// <summary>
/// One rebuild: read the stored snapshot, search Jira, build, mark who is online, write. The slice's only side effects.
/// </summary>
/// <remarks>
/// The rules, ported from <c>reader/teamfloor/run.py</c>:
/// <list type="number">
/// <item>Anything stored that isn't a format-1 snapshot counts as nothing stored.</item>
/// <item>Jira fails: the stored jobs stand, with <c>reader_error</c> saying what and since when, and a fresh <c>generated_at</c>.</item>
/// <item>Either way, each factory is online, offline or stopped by its last heartbeat (#6), so a factory that dies during a Jira outage still shows as gone.</item>
/// <item>Unchanged, and the stored snapshot is younger than the heartbeat: nothing is written.</item>
/// <item>Otherwise the write is conditional on the stored ETag; a <c>412</c> means a newer snapshot stands.</item>
/// <item>The store fails: logged, and the next tick tries again.</item>
/// </list>
/// </remarks>
public sealed partial class RebuildSnapshotHandler(
    IJiraClient jira,
    ISnapshotStore store,
    SnapshotBuilder builder,
    RebuildTracker tracker,
    FactoryRegistry factories,
    IOptions<SnapshotOptions> options,
    TimeProvider time,
    ILogger<RebuildSnapshotHandler> logger)
{
    /// <summary>Wolverine's entry point. Returns nothing, so nothing cascades.</summary>
    public async Task Handle(RebuildSnapshot message, CancellationToken cancellationToken)
        => await RebuildAsync(message, cancellationToken).ConfigureAwait(false);

    public async Task<RebuildOutcome> RebuildAsync(RebuildSnapshot message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (tracker.Covers(message.RequestedAt))
        {
            LogCovered(message.Trigger);
            return RebuildOutcome.Covered;
        }

        StoredSnapshot? stored;
        try
        {
            stored = await store.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SnapshotStoreException e)
        {
            LogStoreFailed(e.Message);
            return RebuildOutcome.StoreFailed;
        }

        var previous = stored is null ? null : SnapshotJson.Decode(stored.Data.Span);
        if (previous is not null)
        {
            // What an earlier run (or another instance) heard: all a reader that has just started knows.
            factories.Remember(previous.Heartbeats());
        }

        var now = time.GetUtcNow();
        tracker.ReadStarting(now);

        TeamSnapshot fresh;
        var outcome = RebuildOutcome.Written;
        try
        {
            var tickets = await jira.SearchAsync(cancellationToken).ConfigureAwait(false);
            fresh = builder.Build(tickets, jira.Site, now);
        }
        catch (JiraReadException e)
        {
            // The last good snapshot stays up, marked with what went wrong and since when.
            LogJiraFailed(e.Message);
            fresh = (previous ?? TeamSnapshot.Empty(now)).WithReaderError(e.Kind, now);
            outcome = RebuildOutcome.JiraFailed;
        }

        // Last, so that a heartbeat that came in during the Jira read counts.
        fresh = fresh.WithLiveness(factories.All(), TimeSpan.FromSeconds(options.Value.OfflineAfterSeconds), now);

        // An unchanged snapshot is written again only once the stored one is older than the heartbeat.
        var heartbeat = TimeSpan.FromSeconds(options.Value.HeartbeatSeconds);
        if (outcome == RebuildOutcome.Written && previous is not null && fresh.HasSameContentAs(previous) && previous.IsYoungerThan(heartbeat, now))
        {
            return RebuildOutcome.Unchanged;
        }

        try
        {
            // Conditional on what was read, even when that wasn't a snapshot: a newer write wins.
            await store.WriteAsync(SnapshotJson.Encode(fresh), stored?.ETag, cancellationToken).ConfigureAwait(false);
        }
        catch (SnapshotConflictException)
        {
            LogConflict();
            return RebuildOutcome.Conflict;
        }
        catch (SnapshotStoreException e)
        {
            LogStoreFailed(e.Message);
            return RebuildOutcome.StoreFailed;
        }

        if (outcome == RebuildOutcome.Written)
        {
            LogWritten(fresh.Jobs.Count, fresh.Factories.Count, fresh.Skipped.UnknownFormat, fresh.Skipped.NoProperty, fresh.Skipped.Invalid);
        }

        return outcome;
    }

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Snapshot written: {Jobs} jobs, {Factories} factories, skipped {UnknownFormat} unknown format, {NoProperty} no property, {Invalid} invalid")]
    private partial void LogWritten(int jobs, int factories, int unknownFormat, int noProperty, int invalid);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Warning, Message = "{Failure}; keeping the last snapshot")]
    private partial void LogJiraFailed(string failure);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "The snapshot changed since it was read; the newer one stands")]
    private partial void LogConflict();

    [LoggerMessage(EventId = 1004, Level = LogLevel.Error, Message = "Snapshot store failed: {Failure}; the next tick tries again")]
    private partial void LogStoreFailed(string failure);

    [LoggerMessage(EventId = 1005, Level = LogLevel.Debug, Message = "Rebuild ({Trigger}) skipped: an earlier read covered it")]
    private partial void LogCovered(RebuildTrigger trigger);
}
