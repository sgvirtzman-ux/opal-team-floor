namespace NNA.Engineering.TeamFloor.Application.Abstractions;

/// <summary>What the reader remembers between rebuilds, in its own process.</summary>
public interface IRebuildLedger
{
    /// <summary>When the last read of the tickets started. A request made before then is already covered by it.</summary>
    DateTimeOffset? LastReadStartedAt { get; }

    void ReadStarted(DateTimeOffset at);

    void Record(RebuildRecord record);

    /// <summary>The last rebuild that read the tickets, and the last write; null before the first.</summary>
    LedgerState Current { get; }
}

/// <summary>How one rebuild that read the tickets ended.</summary>
public sealed record RebuildRecord(
    RebuildOutcome Outcome,
    DateTimeOffset At,
    bool Wrote,
    int Jobs,
    int Factories,
    string? ErrorKind,
    DateTimeOffset? ErrorSince);

public sealed record LedgerState(RebuildRecord? Last, DateTimeOffset? LastWrittenAt);

public enum RebuildOutcome
{
    Written,
    Unchanged,
    Skipped,
    TicketSourceFailed,
}
