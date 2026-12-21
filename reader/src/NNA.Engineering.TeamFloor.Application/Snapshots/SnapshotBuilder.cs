using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NNA.Engineering.TeamFloor.Application.Common.Models;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Snapshots;

/// <summary>
/// Turns Jira tickets into the team snapshot. <b>This class is the allowlist</b>: the only things
/// that reach a screen are a ticket's key, summary, status and link, and the fields of the
/// factory's property read in <see cref="ReadJob"/>, each checked for its type and shape.
/// Anything else in a property is dropped, never passed through.
/// </summary>
/// <remarks>
/// A port of <c>reader/teamfloor/snapshot.py</c>. The patterns are the same, written with
/// <c>[0-9]</c> and <c>\z</c> so that neither Unicode digits nor a trailing newline get past them.
/// </remarks>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "A service injected where it is used, like Fulfillment's Application services.")]
public sealed partial class SnapshotBuilder
{
    public const int SummaryLimit = 300;
    public const int StatusLimit = 60;
    private const int ListLimit = 20;

    /// <summary>The fields read from the property: the same names the snapshot's <c>job</c> carries.</summary>
    public static IReadOnlyList<string> JobFields { get; } =
    [
        "format", "factory", "updated", "job", "repo", "kind", "stage", "round", "round_limit", "risk",
        "surfaces", "gate", "reviews", "cause", "cost_usd", "tokens", "started", "ended", "pr_url",
    ];

    /// <summary>A job without these isn't shown.</summary>
    public static IReadOnlyList<string> Required { get; } = ["factory", "job", "stage"];

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();      // a factory's name

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,119}\z", RegexOptions.CultureInvariant)]
    private static partial Regex JobPattern();       // a job id, a repo

    [GeneratedRegex(@"^[a-z][a-z-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex StagePattern();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z-]{0,29}\z", RegexOptions.CultureInvariant)]
    private static partial Regex WordPattern();      // a verdict, a reviewer, a cause, a surface

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,6})?(Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{1,19}-[0-9]{1,9}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"^https://[^\s<>""'`\\]{1,500}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    /// <summary>The team snapshot for these tickets.</summary>
    /// <param name="tickets">The tickets, as <see cref="Common.Interfaces.IJiraClient.SearchAsync"/> returns them.</param>
    /// <param name="site">The Jira site, for each ticket's link.</param>
    /// <param name="now">When the snapshot is made.</param>
    public TeamSnapshot Build(IEnumerable<FactoryTicket> tickets, string site, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tickets);
        var jobs = new List<TeamJob>();
        int unknownFormat = 0, noProperty = 0, invalid = 0;

        foreach (var ticket in tickets)
        {
            if (ticket.Property is not { ValueKind: JsonValueKind.Object } property)
            {
                noProperty++;
                continue;
            }

            if (!IsKnownFormat(property))
            {
                unknownFormat++;
                continue;
            }

            var key = Text(ticket.Key, KeyPattern());
            var job = ReadJob(property);
            if (key is null || job.Factory is null || job.Job is null || job.Stage is null)
            {
                invalid++;
                continue;
            }

            jobs.Add(new TeamJob(
                job.Factory,
                key,
                CleanSummary(ticket.Summary),
                $"{site}/browse/{key}",
                ticket.Status is null ? null : Cut(ticket.Status, StatusLimit),
                job));
        }

        jobs.Sort((a, b) =>
        {
            var byFactory = string.CompareOrdinal(a.Factory, b.Factory);
            return byFactory != 0 ? byFactory : string.CompareOrdinal(a.Key, b.Key);
        });

        var factories = new SortedDictionary<string, FactoryStatus>(StringComparer.Ordinal);
        foreach (var job in jobs)
        {
            factories.TryAdd(job.Factory, FactoryStatus.Unknown);
        }

        return new TeamSnapshot(
            SnapshotFormat.Current,
            SnapshotTime.Format(now),
            ReaderError: null,
            factories,
            jobs,
            new SkippedCounts(unknownFormat, noProperty, invalid));
    }

    /// <summary>A snapshot with no jobs: what the floor shows before Jira has ever been read.</summary>
    public TeamSnapshot Empty(DateTimeOffset now) => Build([], string.Empty, now);

    // format 1, as a number: not true, not "1", not 2.
    private static bool IsKnownFormat(JsonElement property)
        => property.TryGetProperty("format", out var format)
           && format.ValueKind == JsonValueKind.Number
           && format.GetDouble() == SnapshotFormat.Property;

    // The allowlist. Every field is read through a checker; a value of the wrong type or shape becomes null (or empty).
    private static JobDetails ReadJob(JsonElement p) => new(
        Format: SnapshotFormat.Property,
        Factory: Text(p, "factory", NamePattern()),
        Updated: Text(p, "updated", TimePattern()),
        Job: Text(p, "job", JobPattern()),
        Repo: Text(p, "repo", JobPattern()),
        Kind: Choice(p, "kind", "code", "files", "both"),
        Stage: Text(p, "stage", StagePattern()),
        Round: Count(p, "round"),
        RoundLimit: Count(p, "round_limit"),
        Risk: Choice(p, "risk", "low", "medium", "high"),
        Surfaces: Words(p, "surfaces"),
        Gate: Choice(p, "gate", "PASS", "FAIL"),
        Reviews: Reviews(p, "reviews"),
        Cause: Text(p, "cause", WordPattern()),
        CostUsd: Number(p, "cost_usd", 1_000_000),
        Tokens: Number(p, "tokens", 1e13),
        Started: Text(p, "started", TimePattern()),
        Ended: Text(p, "ended", TimePattern()),
        PrUrl: Text(p, "pr_url", UrlPattern()));

    private static JsonElement? Field(JsonElement property, string name)
        => property.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(string? value, Regex pattern)
        => value is not null && pattern.IsMatch(value) ? value : null;

    private static string? Text(JsonElement property, string name, Regex pattern)
        => Field(property, name) is { ValueKind: JsonValueKind.String } value ? Text(value.GetString(), pattern) : null;

    private static string? Choice(JsonElement property, string name, params string[] allowed)
        => Field(property, name) is { ValueKind: JsonValueKind.String } value && allowed.Contains(value.GetString(), StringComparer.Ordinal)
            ? value.GetString()
            : null;

    // A whole number from 0 to 1000. 1.0 is not a whole number here, as in the Python reader.
    private static int? Count(JsonElement property, string name)
        => Field(property, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var count) && count is >= 0 and <= 1000
            ? count
            : null;

    private static double? Number(JsonElement property, string name, double high)
        => Field(property, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var number) && number >= 0 && number <= high
            ? number
            : null;

    private static List<string> Words(JsonElement property, string name)
    {
        if (Field(property, name) is not { ValueKind: JsonValueKind.Array } list)
        {
            return [];
        }

        return list.EnumerateArray()
            .Take(ListLimit)
            .Where(item => item.ValueKind == JsonValueKind.String && Text(item.GetString(), WordPattern()) is not null)
            .Select(item => item.GetString()!)
            .ToList();
    }

    private static Dictionary<string, string> Reviews(JsonElement property, string name)
    {
        var reviews = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Field(property, name) is not { ValueKind: JsonValueKind.Object } map)
        {
            return reviews;
        }

        foreach (var review in map.EnumerateObject().Take(ListLimit))
        {
            if (Text(review.Name, WordPattern()) is not null
                && review.Value.ValueKind == JsonValueKind.String
                && Text(review.Value.GetString(), WordPattern()) is { } verdict)
            {
                reviews[review.Name] = verdict;
            }
        }

        return reviews;
    }

    // Whitespace runs become single spaces, then the summary is cut to SummaryLimit characters.
    private static string CleanSummary(string? summary)
    {
        if (summary is null)
        {
            return string.Empty;
        }

        var words = summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return Cut(string.Join(' ', words), SummaryLimit);
    }

    // The first `limit` characters, counted as Unicode code points so a surrogate pair is never split.
    private static string Cut(string value, int limit)
    {
        if (value.Length <= limit)
        {
            return value;
        }

        var builder = new StringBuilder(limit);
        var taken = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (taken++ == limit)
            {
                break;
            }

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }
}
