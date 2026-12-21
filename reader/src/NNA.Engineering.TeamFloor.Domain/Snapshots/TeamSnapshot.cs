namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>
/// The team snapshot, format 1: everything the team floor shows. Written as snake_case JSON.
/// It owns its own rules: how it is put together, what a Jira failure does to it, and when
/// two snapshots say the same thing.
/// </summary>
/// <param name="Format">Always <see cref="SnapshotFormat.Current"/> for a snapshot this reader wrote.</param>
/// <param name="GeneratedAt">When the reader made it. Fresh while the reader is alive.</param>
/// <param name="ReaderError">Set while Jira can't be read; the jobs are then the last ones read.</param>
/// <param name="Factories">Every factory with a job on the floor, by name.</param>
/// <param name="Jobs">The jobs, ordered by factory, then ticket key.</param>
/// <param name="Skipped">Tickets left out, by reason.</param>
public sealed record TeamSnapshot(
    int Format,
    DateTimeOffset GeneratedAt,
    ReaderError? ReaderError,
    IReadOnlyDictionary<string, FactoryStatus> Factories,
    IReadOnlyList<TeamJob> Jobs,
    SkippedCounts Skipped)
{
    /// <summary>
    /// A snapshot of these jobs: ordered by factory, then ticket key, with one entry in
    /// <see cref="Factories"/> for every factory that has a job.
    /// </summary>
    public static TeamSnapshot Create(IEnumerable<TeamJob> jobs, SkippedCounts skipped, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(skipped);

        var ordered = jobs.ToList();
        ordered.Sort((a, b) =>
        {
            var byFactory = string.CompareOrdinal(a.Factory, b.Factory);
            return byFactory != 0 ? byFactory : string.CompareOrdinal(a.Key, b.Key);
        });

        var factories = new SortedDictionary<string, FactoryStatus>(StringComparer.Ordinal);
        foreach (var job in ordered)
        {
            factories.TryAdd(job.Factory, FactoryStatus.Unknown);
        }

        return new TeamSnapshot(SnapshotFormat.Current, now, ReaderError: null, factories, ordered, skipped);
    }

    /// <summary>A snapshot with no jobs: what the floor shows before Jira has ever been read.</summary>
    public static TeamSnapshot Empty(DateTimeOffset now) => Create([], SkippedCounts.None, now);

    /// <summary>
    /// This snapshot after a failed Jira read: the same jobs, made <paramref name="now"/>, marked
    /// with what went wrong. An error that was already there keeps its time, so
    /// <see cref="ReaderError.At"/> says when the trouble began, not when it was last seen.
    /// </summary>
    public TeamSnapshot WithReaderError(string kind, DateTimeOffset now)
    {
        var since = ReaderError is { } earlier && earlier.At != default ? earlier.At : now;
        return this with { GeneratedAt = now, ReaderError = new ReaderError(since, kind) };
    }

    /// <summary>
    /// True when this snapshot was made less than <paramref name="heartbeat"/> before <paramref name="now"/>.
    /// An unchanged snapshot is written again only once it stops being young, so the floor can tell
    /// a quiet team from a dead reader by the snapshot's age.
    /// </summary>
    public bool IsYoungerThan(TimeSpan heartbeat, DateTimeOffset now)
    {
        var age = now - GeneratedAt;
        return age >= TimeSpan.Zero && age < heartbeat;
    }

    /// <summary>True when the two snapshots differ in nothing but when they were made.</summary>
    public bool HasSameContentAs(TeamSnapshot? other)
        => other is not null
           && Format == other.Format
           && Equals(ReaderError, other.ReaderError)
           && Equals(Skipped, other.Skipped)
           && Content.SameMap(Factories, other.Factories, (a, b) => Equals(a, b))
           && Content.SameList(Jobs, other.Jobs, (a, b) => a.HasSameContentAs(b));
}

/// <summary>A factory's liveness. All null until the heartbeat (#6) fills them in.</summary>
public sealed record FactoryStatus(string? LastSeen, bool? Online, string? Color)
{
    public static FactoryStatus Unknown { get; } = new(null, null, null);
}

/// <summary>Why the snapshot's jobs may be stale.</summary>
/// <param name="At">When the trouble began, not the latest failed try.</param>
/// <param name="Kind">What went wrong, in words safe to show: no secret, no ticket text.</param>
public sealed record ReaderError(DateTimeOffset At, string Kind);

/// <summary>Tickets the reader left out, by reason.</summary>
public sealed record SkippedCounts(int UnknownFormat, int NoProperty, int Invalid)
{
    public static SkippedCounts None { get; } = new(0, 0, 0);
}

/// <summary>One factory job on the floor: the ticket's allowlisted fields plus the job's.</summary>
public sealed record TeamJob(string Factory, string Key, string Summary, string Url, string? Status, JobDetails Job)
{
    /// <summary>True when both show the same ticket and the same job, list for list.</summary>
    public bool HasSameContentAs(TeamJob? other)
        => other is not null
           && (this with { Job = other.Job }).Equals(other)
           && (Job is null ? other.Job is null : Job.HasSameContentAs(other.Job));
}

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
    string? PrUrl)
{
    /// <summary>True when every field is equal, comparing the surfaces and reviews by what they hold.</summary>
    public bool HasSameContentAs(JobDetails? other)
        => other is not null
           && (this with { Surfaces = other.Surfaces, Reviews = other.Reviews }).Equals(other)
           && Content.SameList(Surfaces, other.Surfaces, (a, b) => a == b)
           && Content.SameMap(Reviews, other.Reviews, (a, b) => a == b);
}

/// <summary>
/// Compares lists and maps by what they hold: a record's own equality compares them by reference.
/// A stored snapshot can lack a list or a map, so a missing one equals only another missing one.
/// </summary>
internal static class Content
{
    public static bool SameList<T>(IReadOnlyList<T>? a, IReadOnlyList<T>? b, Func<T, T, bool> same)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (!SameItem(a[i], b[i], same))
            {
                return false;
            }
        }

        return true;
    }

    public static bool SameMap<T>(IReadOnlyDictionary<string, T>? a, IReadOnlyDictionary<string, T>? b, Func<T, T, bool> same)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (var (key, value) in a)
        {
            if (!b.TryGetValue(key, out var other) || !SameItem(value, other, same))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameItem<T>(T a, T b, Func<T, T, bool> same)
        => a is null || b is null ? a is null && b is null : same(a, b);
}
