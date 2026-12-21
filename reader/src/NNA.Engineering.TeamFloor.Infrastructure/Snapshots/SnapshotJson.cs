using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NNA.Engineering.TeamFloor.Domain.Common;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

/// <summary>
/// The snapshot's JSON (format 1): snake_case, times as <c>yyyy-MM-ddTHH:mm:ssZ</c>. Written through
/// plain wire records so the Domain carries no serialization concerns.
/// </summary>
public static class SnapshotJson
{
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    public static byte[] Write(TeamSnapshot snapshot) =>
        JsonSerializer.SerializeToUtf8Bytes(ToWire(snapshot), SnapshotJsonContext.Default.SnapshotWire);

    /// <summary>The snapshot, or null when the bytes aren't a format 1 snapshot this reader can use.</summary>
    public static TeamSnapshot? TryRead(ReadOnlySpan<byte> json)
    {
        try
        {
            var wire = JsonSerializer.Deserialize(json, SnapshotJsonContext.Default.SnapshotWire);
            return wire is { Format: TeamSnapshot.CurrentFormat } ? FromWire(wire) : null;
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException or NullReferenceException or InvalidOperationException)
        {
            return null;
        }
    }

    private static SnapshotWire ToWire(TeamSnapshot s) => new(
        s.Format,
        Time(s.GeneratedAt),
        s.ReaderError is { } e ? new ReaderErrorWire(Time(e.At), e.Kind) : null,
        s.Factories.ToDictionary(f => f.Key, f => new FactoryWire(f.Value.LastSeen, f.Value.Online, f.Value.Color), StringComparer.Ordinal),
        s.Jobs.Select(j => new JobWire(j.Factory, j.Key, j.Summary, j.Url, j.Status, ToWire(j.Job))).ToList(),
        new SkippedWire(s.Skipped.UnknownFormat, s.Skipped.NoProperty, s.Skipped.Invalid));

    private static FactoryJobWire ToWire(FactoryJob j) => new(
        j.Format, j.Factory, j.Updated, j.Job, j.Repo, j.Kind, j.Stage, j.Round, j.RoundLimit, j.Risk, [.. j.Surfaces], j.Gate,
        j.Reviews.ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal), j.Cause, j.CostUsd, j.Tokens, j.Started, j.Ended, j.PrUrl);

    private static TeamSnapshot FromWire(SnapshotWire w) => new(
        w.Format,
        Time(w.GeneratedAt!),
        w.ReaderError is { } e ? new ReaderError(Time(e.At!), e.Kind!) : null,
        new ValueMap<FactoryEntry>((w.Factories ?? []).Select(f => new KeyValuePair<string, FactoryEntry>(f.Key, new(f.Value.LastSeen, f.Value.Online, f.Value.Color)))),
        new ValueList<TeamJob>((w.Jobs ?? []).Select(j => new TeamJob(j.Factory!, j.Key!, j.Summary ?? "", j.Url!, j.Status, FromWire(j.Job!)))),
        w.Skipped is { } k ? new SkippedCounts(k.UnknownFormat, k.NoProperty, k.Invalid) : SkippedCounts.None);

    private static FactoryJob FromWire(FactoryJobWire j) => new(
        j.Format, j.Factory, j.Updated, j.Job, j.Repo, j.Kind, j.Stage, j.Round, j.RoundLimit, j.Risk, new ValueList<string>(j.Surfaces ?? []), j.Gate,
        new ValueMap<string>(j.Reviews ?? []), j.Cause, j.CostUsd, j.Tokens, j.Started, j.Ended, j.PrUrl);

    private static string Time(DateTimeOffset when) => SnapshotTime.Of(when).ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset Time(string text) =>
        DateTimeOffset.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}

internal sealed record SnapshotWire(int Format, string? GeneratedAt, ReaderErrorWire? ReaderError, Dictionary<string, FactoryWire>? Factories, List<JobWire>? Jobs, SkippedWire? Skipped);

internal sealed record ReaderErrorWire(string? At, string? Kind);

internal sealed record FactoryWire(string? LastSeen, bool? Online, string? Color);

internal sealed record JobWire(string? Factory, string? Key, string? Summary, string? Url, string? Status, FactoryJobWire? Job);

internal sealed record FactoryJobWire(
    int? Format, string? Factory, string? Updated, string? Job, string? Repo, string? Kind, string? Stage, int? Round, int? RoundLimit,
    string? Risk, List<string>? Surfaces, string? Gate, Dictionary<string, string>? Reviews, string? Cause, double? CostUsd, double? Tokens,
    string? Started, string? Ended, string? PrUrl);

internal sealed record SkippedWire(int UnknownFormat, int NoProperty, int Invalid);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(SnapshotWire))]
internal sealed partial class SnapshotJsonContext : JsonSerializerContext;
