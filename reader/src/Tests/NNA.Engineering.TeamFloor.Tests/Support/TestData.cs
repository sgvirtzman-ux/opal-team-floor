using System.Text.Json.Nodes;

namespace NNA.Engineering.TeamFloor.Tests.Support;

internal static class TestData
{
    public const string Token = "SENTINEL-JIRA-TOKEN";
    public const string Site = "https://jira.test";
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    /// <summary>A valid <c>opal.factory.job</c> property; <paramref name="extra"/> overrides or adds fields.</summary>
    public static JsonObject Prop(string factory = "sam", string job = "001-add-a-thing", string? stage = "build", params (string Name, JsonNode? Value)[] extra)
    {
        var p = new JsonObject
        {
            ["format"] = 1, ["factory"] = factory, ["updated"] = "2026-12-20T17:59:00Z", ["job"] = job, ["repo"] = null,
            ["kind"] = "code", ["stage"] = stage, ["round"] = 1, ["round_limit"] = 3, ["risk"] = "low",
            ["surfaces"] = new JsonArray(), ["gate"] = null, ["reviews"] = new JsonObject(), ["cause"] = null,
            ["cost_usd"] = 0.5, ["started"] = "2026-12-20T17:00:00Z", ["ended"] = null, ["pr_url"] = null,
        };
        foreach (var (name, value) in extra)
        {
            p[name] = value;
        }

        return p;
    }

    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "fixtures", "team-snapshot.json")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("can't find the repo root (fixtures/team-snapshot.json)");
    }
}
