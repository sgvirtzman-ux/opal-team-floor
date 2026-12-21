namespace NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;

/// <summary>The command: rebuild the team snapshot from the tickets.</summary>
/// <param name="RequestedAt">When the rebuild was asked for (the doorbell's ring, or the tick).</param>
/// <param name="Reason">Who asked.</param>
public sealed record RebuildSnapshot(DateTimeOffset RequestedAt, RebuildReason Reason);

public enum RebuildReason
{
    Doorbell,
    Tick,
}
