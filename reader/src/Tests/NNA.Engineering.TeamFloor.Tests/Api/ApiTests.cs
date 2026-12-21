using System.Net;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Api;

/// <summary>The App Service host: the doorbell, app-info, health, the tick and startup checks. Ported from <c>TheFunctionApp</c>.</summary>
public sealed class ApiTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-key-wrong-key-wrong-key")]
    public async Task A_ring_without_the_right_key_is_refused_and_rebuilds_nothing(string? key)
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        var answer = await client.SendAsync(ReaderAppFactory.Ring(key));

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        await Task.Delay(800);
        Assert.Equal(0, app.Jira.Calls);
    }

    [Fact]
    public async Task A_ring_with_the_key_is_accepted_and_rebuilds_after_the_delay()
    {
        await using var app = new ReaderAppFactory(new() { ["Doorbell:DelaySeconds"] = "1" });
        var client = app.CreateClient();

        var answer = await client.SendAsync(ReaderAppFactory.Ring());

        Assert.Equal(HttpStatusCode.Accepted, answer.StatusCode);
        Assert.Equal(0, app.Jira.Calls);  // scheduled, not run
        await ReaderAppFactory.WaitUntilAsync(() => app.Store.Writes.Count == 1, "the scheduled rebuild wrote");
    }

    [Fact]
    public async Task A_ring_rebuilds_through_the_apps_own_jira_client()
    {
        var jira = new FakeJira();
        jira.Add("PROJ-1", "a", TestData.Prop());
        await using var server = await FakeJiraServer.StartAsync(jira);
        await using var app = new ReaderAppFactory(new() { ["Jira:Site"] = server.Site }, fakeJira: false);
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(ReaderAppFactory.Ring())).StatusCode);

        await ReaderAppFactory.WaitUntilAsync(() => app.Store.Writes.Count == 1, "the rebuild wrote");
        Assert.Contains("PROJ-1", System.Text.Encoding.UTF8.GetString(app.Store.Data!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task App_info_and_health_answer()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        Assert.Contains("NNA.Engineering.TeamFloor", await client.GetStringAsync("/app-info"), StringComparison.Ordinal);
        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
    }

    [Fact]
    public async Task The_job_publishes_a_rebuild_every_tick()
    {
        await using var app = new ReaderAppFactory(new() { ["Snapshot:TickSeconds"] = "1" });
        _ = app.CreateClient();

        await ReaderAppFactory.WaitUntilAsync(() => app.Jira.Calls >= 2, "two ticks rebuilt", seconds: 15);
    }

    [Fact]
    public async Task A_bad_setting_stops_startup_and_is_named_without_its_value()
    {
        await using var app = new ReaderAppFactory(new() { ["Jira:Token"] = "", ["Snapshot:HeartbeatSeconds"] = "5" });

        var error = Record.Exception(() => app.CreateClient());

        Assert.NotNull(error);
        Assert.Contains("Jira:Token is not set", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Snapshot:HeartbeatSeconds", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(TestData.Token, error.ToString(), StringComparison.Ordinal);
    }
}
