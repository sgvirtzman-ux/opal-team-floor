namespace NNA.Engineering.TeamFloor.Application.Common.Options;

/// <summary>The <c>Snapshot</c> settings: what the snapshot covers and how often it is rebuilt.</summary>
public sealed class SnapshotOptions
{
    public const string Section = "Snapshot";

    /// <summary>How long a finished job stays on the floor, in days (0–365).</summary>
    public int DoneHideDays { get; set; } = 7;

    /// <summary>An unchanged snapshot is written again once the stored one is this old, in seconds (10–3600).</summary>
    public int HeartbeatSeconds { get; set; } = 50;

    /// <summary>How often the reader rebuilds without a doorbell, in seconds (1–3600).</summary>
    public int TickSeconds { get; set; } = 60;

    /// <summary>A factory whose last heartbeat is older than this is shown offline, in seconds (30–86400).</summary>
    public int OfflineAfterSeconds { get; set; } = 180;

    /// <summary>For local runs: write the snapshot to this file instead of Azure Blob Storage.</summary>
    public string? OutFile { get; set; }
}
