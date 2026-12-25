namespace NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;

/// <summary>Rebuild the team snapshot from Jira. Handled one at a time on the <c>snapshot-rebuild</c> local queue.</summary>
/// <param name="RequestedAt">When the change it's for was announced: the ring or the tick, not the delivery.</param>
/// <param name="Trigger">What asked for it.</param>
public sealed record RebuildSnapshot(DateTimeOffset RequestedAt, RebuildTrigger Trigger)
{
    public const string Queue = "snapshot-rebuild";
}

public enum RebuildTrigger
{
    /// <summary>Jira Automation rang <c>POST /doorbell</c>: a ticket changed.</summary>
    Doorbell,

    /// <summary>The periodic timer: catches anything a lost ring missed, and keeps the snapshot fresh.</summary>
    Tick,

    /// <summary>A factory's heartbeat changed what the floor shows: it started, stopped or came back.</summary>
    Heartbeat,
}

/// <summary>What one rebuild did.</summary>
public enum RebuildOutcome
{
    /// <summary>A new snapshot was written.</summary>
    Written,

    /// <summary>Nothing changed and the stored snapshot is younger than the heartbeat: nothing written.</summary>
    Unchanged,

    /// <summary>Jira failed: the last snapshot was written again, marked with a <c>reader_error</c>.</summary>
    JiraFailed,

    /// <summary>An earlier read started after this was requested, so it already covered it.</summary>
    Covered,

    /// <summary>Someone else wrote the snapshot since it was read; theirs stands.</summary>
    Conflict,

    /// <summary>The store failed; the next tick tries again.</summary>
    StoreFailed,
}
