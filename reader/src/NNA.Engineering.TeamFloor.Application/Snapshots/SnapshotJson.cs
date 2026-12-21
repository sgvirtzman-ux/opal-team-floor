using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Snapshots;

/// <summary>The snapshot as JSON: snake_case names, nulls written out, one line and a newline.</summary>
public static class SnapshotJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false,
    };

    public static byte[] Encode(TeamSnapshot snapshot)
        => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snapshot, Options) + "\n");

    /// <summary>A stored snapshot, or null when it isn't one this reader wrote (not JSON, not format 1).</summary>
    public static TeamSnapshot? Decode(ReadOnlySpan<byte> data)
    {
        try
        {
            var node = JsonNode.Parse(data);
            if (node is not JsonObject root
                || root["format"] is not JsonValue format
                || format.GetValueKind() != JsonValueKind.Number
                || format.GetValue<double>() != SnapshotFormat.Current)
            {
                return null;
            }

            return root.Deserialize<TeamSnapshot>(Options);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>True when two snapshots differ in nothing but when they were made.</summary>
    public static bool SameContent(TeamSnapshot? a, TeamSnapshot? b)
    {
        if (a is null || b is null)
        {
            return false;
        }

        var left = JsonSerializer.SerializeToNode(a with { GeneratedAt = string.Empty }, Options);
        var right = JsonSerializer.SerializeToNode(b with { GeneratedAt = string.Empty }, Options);
        return JsonNode.DeepEquals(left, right);
    }
}
