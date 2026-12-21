using System.Text.Json;
using NNA.Engineering.TeamFloor.Domain.Common;

namespace NNA.Engineering.TeamFloor.Domain.Snapshots.Allowlist;

/// <summary>Why a ticket's property didn't make it onto the floor, or that it did.</summary>
public enum PropertyVerdict
{
    Accepted,
    NoProperty,
    UnknownFormat,
}

/// <summary>
/// The allowlist: reads a factory's issue property into a <see cref="FactoryJob"/>. Only the fields
/// listed here are read, each checked for its type and shape. A value that fails its check becomes
/// null (or empty); a field that isn't listed is never looked at.
/// </summary>
public static class FactoryJobReader
{
    /// <summary>The property formats this reader understands.</summary>
    public const int KnownFormat = 1;

    private const int MaxListItems = 20;

    public static (PropertyVerdict Verdict, FactoryJob? Job) Read(JsonElement? property)
    {
        if (property is not { ValueKind: JsonValueKind.Object } p)
        {
            return (PropertyVerdict.NoProperty, null);
        }
        var format = KnownFormatOf(Field(p, "format"));
        if (format is null)
        {
            return (PropertyVerdict.UnknownFormat, null);
        }
        var job = new FactoryJob(
            Format: format,
            Factory: Text(Field(p, "factory"), Patterns.FactoryName().IsMatch),
            Updated: Text(Field(p, "updated"), Patterns.Time().IsMatch),
            Job: Text(Field(p, "job"), Patterns.JobId().IsMatch),
            Repo: Text(Field(p, "repo"), Patterns.JobId().IsMatch),
            Kind: Choice(Field(p, "kind"), "code", "files", "both"),
            Stage: Text(Field(p, "stage"), Patterns.Stage().IsMatch),
            Round: Count(Field(p, "round")),
            RoundLimit: Count(Field(p, "round_limit")),
            Risk: Choice(Field(p, "risk"), "low", "medium", "high"),
            Surfaces: Words(Field(p, "surfaces")),
            Gate: Choice(Field(p, "gate"), "PASS", "FAIL"),
            Reviews: Reviews(Field(p, "reviews")),
            Cause: Text(Field(p, "cause"), Patterns.Word().IsMatch),
            CostUsd: Number(Field(p, "cost_usd"), 1_000_000),
            Tokens: Number(Field(p, "tokens"), 1e13),
            Started: Text(Field(p, "started"), Patterns.Time().IsMatch),
            Ended: Text(Field(p, "ended"), Patterns.Time().IsMatch),
            PrUrl: Text(Field(p, "pr_url"), Patterns.HttpsUrl().IsMatch));
        return (PropertyVerdict.Accepted, job);
    }

    /// <summary>A job needs these three to be placed on the floor at all.</summary>
    public static bool HasWhatTheFloorNeeds(FactoryJob job) => job is { Factory: not null, Job: not null, Stage: not null };

    private static JsonElement? Field(JsonElement obj, string name) => obj.TryGetProperty(name, out var value) ? value : null;

    // The number 1, written as 1 or 1.0: not true, not "1".
    private static int? KnownFormatOf(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) && d == KnownFormat ? KnownFormat : null;

    private static string? Text(JsonElement? value, Func<string, bool> shape) =>
        value is { ValueKind: JsonValueKind.String } v && v.GetString() is { } s && shape(s) ? s : null;

    private static string? Choice(JsonElement? value, params string[] allowed) =>
        value is { ValueKind: JsonValueKind.String } v && v.GetString() is { } s && allowed.Contains(s, StringComparer.Ordinal) ? s : null;

    // A whole number written without a fraction or exponent, from 0 to 1000.
    private static int? Count(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Number } v && IsPlainInteger(v) && v.TryGetInt64(out var n) && n is >= 0 and <= 1000 ? (int)n : null;

    private static double? Number(JsonElement? value, double high) =>
        value is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) && double.IsFinite(d) && d >= 0 && d <= high ? d : null;

    private static bool IsPlainInteger(JsonElement number)
    {
        var raw = number.GetRawText();
        return !raw.Contains('.', StringComparison.Ordinal) && !raw.Contains('e', StringComparison.OrdinalIgnoreCase);
    }

    private static ValueList<string> Words(JsonElement? value)
    {
        if (value is not { ValueKind: JsonValueKind.Array } list)
        {
            return ValueList<string>.Empty;
        }
        return new ValueList<string>(list.EnumerateArray()
            .Take(MaxListItems)
            .Select(item => Text(item, Patterns.Word().IsMatch))
            .OfType<string>());
    }

    private static ValueMap<string> Reviews(JsonElement? value)
    {
        if (value is not { ValueKind: JsonValueKind.Object } map)
        {
            return ValueMap<string>.Empty;
        }
        return new ValueMap<string>(map.EnumerateObject()
            .Take(MaxListItems)
            .Where(entry => Patterns.Word().IsMatch(entry.Name))
            .Select(entry => (entry.Name, Verdict: Text(entry.Value, Patterns.Word().IsMatch)))
            .Where(entry => entry.Verdict is not null)
            .Select(entry => new KeyValuePair<string, string>(entry.Name, entry.Verdict!)));
    }
}
