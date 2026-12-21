using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Snapshots;

/// <summary>The snapshot as JSON: snake_case names, nulls written out, one line and a newline.</summary>
public static class SnapshotJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false,
        Converters = { new TimeConverter() },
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

    /// <summary>
    /// The snapshot's own times (<c>generated_at</c>, <c>reader_error.at</c>) as <see cref="SnapshotTime"/>
    /// writes them. A stored time that isn't one reads as the earliest time there is, so the rest of
    /// the snapshot still stands: it is then never young, and an error's start is taken as unknown.
    /// </summary>
    private sealed class TimeConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                reader.Skip();
                return default;
            }

            return SnapshotTime.Parse(reader.GetString()) ?? default;
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
            => writer.WriteStringValue(SnapshotTime.Format(value));
    }
}
