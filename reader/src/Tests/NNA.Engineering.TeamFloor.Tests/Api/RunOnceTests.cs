using System.Text.Json.Nodes;
using NNA.Engineering.TeamFloor.Api.Common;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Api;

/// <summary><c>dotnet run -- --once --out file</c> against a real HTTP fake Jira. Ported from the Python CLI test.</summary>
public sealed class RunOnceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "teamfloor-once-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task It_runs_once_writes_the_file_and_exits_zero()
    {
        var jira = new FakeJira();
        jira.Add("PROJ-1", "a", TestData.Prop());
        await using var server = await FakeJiraServer.StartAsync(jira);
        var output = Path.Combine(_folder, "web", "snapshot.json");

        Assert.Equal(0, await RunOnce.RunAsync(Args(server.Site, "--out", output)));
        Assert.Equal("PROJ-1", (string)JsonNode.Parse(await File.ReadAllTextAsync(output))!["jobs"]![0]!["key"]!);
        Assert.Equal(["snapshot.json"], Directory.GetFiles(Path.GetDirectoryName(output)!).Select(Path.GetFileName));
        Assert.Equal(0, await RunOnce.RunAsync(Args(server.Site, "--out", output)));  // unchanged is fine too
    }

    [Fact]
    public async Task Jira_failing_exits_one_and_a_bad_setting_exits_two()
    {
        var jira = new FakeJira();
        jira.FailWith(500);
        await using var server = await FakeJiraServer.StartAsync(jira);
        var output = Path.Combine(_folder, "snapshot.json");

        Assert.Equal(1, await RunOnce.RunAsync(Args(server.Site, "--out", output)));
        Assert.Equal(2, await RunOnce.RunAsync(Args("not-a-site", "--out", output)));
    }

    private static string[] Args(string site, params string[] more) =>
    [
        RunOnce.Switch, $"--Jira:Site={site}", "--Jira:Email=reader@example.com", $"--Jira:Token={TestData.Token}",
        "--Jira:Projects=PROJ,OPS", "--Jira:StageField=Factory stage", .. more,
    ];

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
