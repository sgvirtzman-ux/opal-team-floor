using System.Text.Json;

namespace NNA.Engineering.TeamFloor.Domain.Tests;

internal static class Json
{
    public static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    /// <summary>A property in format 1, with every field good, and any fields overridden (raw JSON values).</summary>
    public static JsonElement Property(params (string Name, string RawJson)[] overrides)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["format"] = "1",
            ["factory"] = "\"sam\"",
            ["updated"] = "\"2026-12-20T17:59:00Z\"",
            ["job"] = "\"001-add-a-thing\"",
            ["repo"] = "null",
            ["kind"] = "\"code\"",
            ["stage"] = "\"build\"",
            ["round"] = "1",
            ["round_limit"] = "3",
            ["risk"] = "\"low\"",
            ["surfaces"] = "[]",
            ["gate"] = "null",
            ["reviews"] = "{}",
            ["cause"] = "null",
            ["cost_usd"] = "0.5",
            ["started"] = "\"2026-12-20T17:00:00Z\"",
            ["ended"] = "null",
            ["pr_url"] = "null",
        };
        foreach (var (name, raw) in overrides)
        {
            if (raw == "<absent>")
            {
                fields.Remove(name);
            }
            else
            {
                fields[name] = raw;
            }
        }
        return Parse("{" + string.Join(",", fields.Select(f => $"\"{f.Key}\":{f.Value}")) + "}");
    }
}
