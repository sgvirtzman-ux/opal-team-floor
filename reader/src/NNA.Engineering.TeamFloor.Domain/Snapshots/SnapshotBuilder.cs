using System.Text;
using NNA.Engineering.TeamFloor.Domain.Common;
using NNA.Engineering.TeamFloor.Domain.Snapshots.Allowlist;
using NNA.Engineering.TeamFloor.Domain.Tickets;

namespace NNA.Engineering.TeamFloor.Domain.Snapshots;

/// <summary>Tickets in, the team snapshot out. Pure: the same tickets, site and time give the same snapshot.</summary>
public static class SnapshotBuilder
{
    private const int MaxSummary = 300;
    private const int MaxStatus = 60;

    /// <param name="tickets">The tickets, as the ticket source returned them.</param>
    /// <param name="site">The Jira site, with no trailing slash: links are <c>{site}/browse/{key}</c>.</param>
    /// <param name="now">When the snapshot is made.</param>
    public static TeamSnapshot Build(IEnumerable<TicketRecord> tickets, string site, DateTimeOffset now)
    {
        var jobs = new List<TeamJob>();
        var factories = new SortedDictionary<string, FactoryEntry>(StringComparer.Ordinal);
        int unknownFormat = 0, noProperty = 0, invalid = 0;

        foreach (var ticket in tickets)
        {
            var (verdict, job) = FactoryJobReader.Read(ticket.Property);
            switch (verdict)
            {
                case PropertyVerdict.NoProperty:
                    noProperty++;
                    continue;
                case PropertyVerdict.UnknownFormat:
                    unknownFormat++;
                    continue;
            }
            var key = ticket.Key is { } k && Patterns.TicketKey().IsMatch(k) ? k : null;
            if (key is null || !FactoryJobReader.HasWhatTheFloorNeeds(job!))
            {
                invalid++;
                continue;
            }
            factories.TryAdd(job!.Factory!, FactoryEntry.Unknown);
            jobs.Add(new TeamJob(
                job.Factory!,
                key,
                CleanSummary(ticket.Summary),
                $"{site}/browse/{key}",
                ticket.Status is null ? null : FirstCodePoints(ticket.Status, MaxStatus),
                job));
        }

        jobs.Sort((a, b) => string.CompareOrdinal(a.Factory, b.Factory) is var c and not 0 ? c : string.CompareOrdinal(a.Key, b.Key));
        return new TeamSnapshot(
            TeamSnapshot.CurrentFormat,
            SnapshotTime.Of(now),
            null,
            new ValueMap<FactoryEntry>(factories),
            new ValueList<TeamJob>(jobs),
            new SkippedCounts(unknownFormat, noProperty, invalid));
    }

    /// <summary>Whitespace collapsed to single spaces, trimmed, and cut to 300 characters.</summary>
    internal static string CleanSummary(string? summary)
    {
        if (summary is null)
        {
            return "";
        }
        var words = summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return FirstCodePoints(string.Join(' ', words), MaxSummary);
    }

    // Cut by Unicode code points, never through the middle of a surrogate pair.
    private static string FirstCodePoints(string text, int count)
    {
        var builder = new StringBuilder();
        var taken = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (taken++ == count)
            {
                break;
            }
            builder.Append(rune.ToString());
        }
        return builder.ToString();
    }
}
