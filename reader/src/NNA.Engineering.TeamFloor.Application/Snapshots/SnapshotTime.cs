using System.Globalization;

namespace NNA.Engineering.TeamFloor.Application.Snapshots;

/// <summary>The snapshot's timestamps: UTC, to the second, as <c>2026-12-20T18:00:00Z</c>.</summary>
public static class SnapshotTime
{
    private const string Pattern = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    public static string Format(DateTimeOffset when)
        => when.UtcDateTime.ToString(Pattern, CultureInfo.InvariantCulture);

    public static DateTimeOffset? Parse(string? text)
        => DateTimeOffset.TryParseExact(text, Pattern, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when)
            ? when
            : null;
}
