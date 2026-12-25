namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>
/// The team snapshot, format 1: everything the team floor shows. Written as snake_case JSON.
/// It owns its own rules: how it is put together, what a Jira failure does to it, which of its
/// factories are online, and when two snapshots say the same thing.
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
    // A stored snapshot can lack its factories, or have a null for one.
    private static readonly Dictionary<string, FactoryStatus> NoFactories = [];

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
    /// This snapshot with each factory's liveness worked out afresh from when it was last heard
    /// from: online if that was no longer than <paramref name="offlineAfter"/> ago, offline if it
    /// was longer or the factory said it was stopping, and unknown if it never was.
    /// </summary>
    public TeamSnapshot WithLiveness(IReadOnlyDictionary<string, FactoryHeartbeat> heard, TimeSpan offlineAfter, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(heard);

        var factories = new SortedDictionary<string, FactoryStatus>(StringComparer.Ordinal);
        foreach (var (name, status) in Factories ?? NoFactories)
        {
            factories[name] = FactoryStatus.From(heard.GetValueOrDefault(name), offlineAfter, now, status?.Color);
        }

        return this with { Factories = factories };
    }

    /// <summary>
    /// When each factory was last heard from, as this snapshot recorded it. A reader that has just
    /// started picks up from here: the stored snapshot is the only record that outlives the process.
    /// </summary>
    public IEnumerable<KeyValuePair<string, FactoryHeartbeat>> Heartbeats()
    {
        foreach (var (name, status) in Factories ?? NoFactories)
        {
            if (status?.LastSeen is { } at && at != default)
            {
                yield return new(name, new FactoryHeartbeat(at, status.Stopped));
            }
        }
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

/// <summary>A factory's liveness, from its heartbeat. Unknown for a factory that has never sent one.</summary>
/// <param name="LastSeen">When the reader last heard from it, or null if it never has.</param>
/// <param name="Online">True if that was recent, false if it wasn't or the factory stopped, null if never heard from.</param>
/// <param name="Color">The factory's own color. Nothing sets it yet.</param>
/// <param name="Stopped">True when the last word was a clean stop, not silence.</param>
public sealed record FactoryStatus(DateTimeOffset? LastSeen, bool? Online, string? Color, bool Stopped = false)
{
    public static FactoryStatus Unknown { get; } = new(null, null, null);

    /// <summary>The status that <paramref name="last"/> makes at <paramref name="now"/>.</summary>
    public static FactoryStatus From(FactoryHeartbeat? last, TimeSpan offlineAfter, DateTimeOffset now, string? color)
        => last is null
            ? Unknown with { Color = color }
            : new FactoryStatus(last.At, !last.Stopped && now - last.At <= offlineAfter, color, last.Stopped);
}

/// <summary>The last word from a factory.</summary>
/// <param name="At">When the reader received it, by the reader's clock.</param>
/// <param name="Stopped">True when the factory said it was stopping.</param>
public sealed record FactoryHeartbeat(DateTimeOffset At, bool Stopped)
{
    /// <summary>True when this one is the later word of the two.</summary>
    public bool IsNewerThan(FactoryHeartbeat? other) => other is null || At > other.At;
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
