using NNA.Engineering.TeamFloor.Domain.Common;

namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>The team snapshot the floor reads: format 1 (the epic's §5).</summary>
public sealed record TeamSnapshot(
    int Format,
    DateTimeOffset GeneratedAt,
    ReaderError? ReaderError,
    ValueMap<FactoryEntry> Factories,
    ValueList<TeamJob> Jobs,
    SkippedCounts Skipped)
{
    /// <summary>The snapshot format this reader writes and understands.</summary>
    public const int CurrentFormat = 1;

    public static TeamSnapshot Empty(DateTimeOffset now) =>
        new(CurrentFormat, SnapshotTime.Of(now), null, ValueMap<FactoryEntry>.Empty, ValueList<TeamJob>.Empty, SkippedCounts.None);

    /// <summary>True when the two differ in nothing but when they were made.</summary>
    public bool HasSameContentAs(TeamSnapshot other) => this with { GeneratedAt = other.GeneratedAt } == other;

    /// <summary>
    /// What to show when the tickets couldn't be read: this snapshot's jobs, still standing, made now, with
    /// the error and the time the trouble began (kept from an earlier error, so it doesn't move on each try).
    /// </summary>
    public TeamSnapshot WithReaderError(string kind, DateTimeOffset now) =>
        this with { GeneratedAt = SnapshotTime.Of(now), ReaderError = new ReaderError(ReaderError?.At ?? SnapshotTime.Of(now), kind) };
}

/// <summary>One ticket's job on the floor.</summary>
public sealed record TeamJob(string Factory, string Key, string Summary, string Url, string? Status, FactoryJob Job);

/// <summary>A factory seen in the tickets. LastSeen and Online come with per-factory heartbeats (#6); until then all null.</summary>
public sealed record FactoryEntry(string? LastSeen, bool? Online, string? Color)
{
    public static FactoryEntry Unknown { get; } = new(null, null, null);
}

/// <summary>How many tickets were left off the floor, and why.</summary>
public sealed record SkippedCounts(int UnknownFormat, int NoProperty, int Invalid)
{
    public static SkippedCounts None { get; } = new(0, 0, 0);
}

/// <summary>Why the last read failed, and since when it has been failing.</summary>
public sealed record ReaderError(DateTimeOffset At, string Kind);

/// <summary>
/// The fields of a factory's issue property that may reach a screen, each already checked by the
/// allowlist. A value that failed its check is null (or empty, for lists and maps).
/// </summary>
public sealed record FactoryJob(
    int? Format,
    string? Factory,
    string? Updated,
    string? Job,
    string? Repo,
    string? Kind,
    string? Stage,
    int? Round,
    int? RoundLimit,
    string? Risk,
    ValueList<string> Surfaces,
    string? Gate,
    ValueMap<string> Reviews,
    string? Cause,
    double? CostUsd,
    double? Tokens,
    string? Started,
    string? Ended,
    string? PrUrl);
