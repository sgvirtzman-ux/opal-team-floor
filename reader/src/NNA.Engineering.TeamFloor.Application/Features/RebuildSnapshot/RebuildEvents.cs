using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;

/// <summary>How a rebuild ended. Each kind is its own event, so later slices can subscribe to just the one they need.</summary>
public abstract record RebuildFinished(RebuildSnapshot Request)
{
    public abstract RebuildOutcome Outcome { get; }
}

/// <summary>A new snapshot is stored. The push doorbell (#7) subscribes to this one.</summary>
public sealed record SnapshotWritten(RebuildSnapshot Request, int Jobs, int Factories, SkippedCounts Skipped) : RebuildFinished(Request)
{
    public override RebuildOutcome Outcome => RebuildOutcome.Written;
}

/// <summary>Nothing changed, or another writer got there first (<paramref name="Conflict"/>).</summary>
public sealed record SnapshotUnchanged(RebuildSnapshot Request, bool Conflict) : RebuildFinished(Request)
{
    public override RebuildOutcome Outcome => RebuildOutcome.Unchanged;
}

/// <summary>A read that started after this request already covered it.</summary>
public sealed record RebuildSkipped(RebuildSnapshot Request) : RebuildFinished(Request)
{
    public override RebuildOutcome Outcome => RebuildOutcome.Skipped;
}

/// <summary>The tickets couldn't be read; the last snapshot stands, marked with why and since when.</summary>
public sealed record TicketSourceFailed(RebuildSnapshot Request, string Kind, DateTimeOffset Since) : RebuildFinished(Request)
{
    public override RebuildOutcome Outcome => RebuildOutcome.TicketSourceFailed;
}
