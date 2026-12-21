namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>
/// The team snapshot, format 1: everything the team floor shows. Written as snake_case JSON.
/// </summary>
/// <param name="Format">Always <see cref="SnapshotFormat.Current"/> for a snapshot this reader wrote.</param>
/// <param name="GeneratedAt">When the reader made it, as <c>yyyy-MM-ddTHH:mm:ssZ</c>. Fresh while the reader is alive.</param>
/// <param name="ReaderError">Set while Jira can't be read; the jobs are then the last ones read.</param>
/// <param name="Factories">Every factory with a job on the floor, by name.</param>
/// <param name="Jobs">The jobs, ordered by factory, then ticket key.</param>
/// <param name="Skipped">Tickets left out, by reason.</param>
public sealed record TeamSnapshot(
    int Format,
    string GeneratedAt,
    ReaderError? ReaderError,
    IReadOnlyDictionary<string, FactoryStatus> Factories,
    IReadOnlyList<TeamJob> Jobs,
    SkippedCounts Skipped);

/// <summary>A factory's liveness. All null until the heartbeat (#6) fills them in.</summary>
public sealed record FactoryStatus(string? LastSeen, bool? Online, string? Color)
{
    public static FactoryStatus Unknown { get; } = new(null, null, null);
}

/// <summary>Why the snapshot's jobs may be stale.</summary>
/// <param name="At">When the trouble began, not the latest failed try.</param>
/// <param name="Kind">What went wrong, in words safe to show: no secret, no ticket text.</param>
public sealed record ReaderError(string At, string Kind);

/// <summary>Tickets the reader left out, by reason.</summary>
public sealed record SkippedCounts(int UnknownFormat, int NoProperty, int Invalid)
{
    public static SkippedCounts None { get; } = new(0, 0, 0);
}

/// <summary>One factory job on the floor: the ticket's allowlisted fields plus the job's.</summary>
public sealed record TeamJob(string Factory, string Key, string Summary, string Url, string? Status, JobDetails Job);

/// <summary>
/// The allowlisted fields of a ticket's <c>opal.factory.job</c> property. A field whose value
/// had the wrong type or shape is null (or empty); nothing else from the property is kept.
/// </summary>
public sealed record JobDetails(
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
    IReadOnlyList<string> Surfaces,
    string? Gate,
    IReadOnlyDictionary<string, string> Reviews,
    string? Cause,
    double? CostUsd,
    double? Tokens,
    string? Started,
    string? Ended,
    string? PrUrl);
