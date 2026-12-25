using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Application.Factories.RecordHeartbeat;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Factories.RecordHeartbeat;

/// <summary><c>POST /heartbeat</c> through the whole app: who is let in, what a body must be, and what reaches the floor.</summary>
public sealed class RecordHeartbeatTests
{
    [Fact]
    public async Task A_factorys_first_heartbeat_puts_it_online_on_the_floor_without_waiting_for_the_tick()
    {
        await using var app = new ReaderAppFactory();
        app.Jira.Tickets = [CountingJira.Ticket("PROJ-1", "alex"), CountingJira.Ticket("PROJ-2", "sam")];
        var client = app.CreateClient();

        var answer = await client.SendAsync(ReaderAppFactory.Beat());

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await ReaderAppFactory.WaitUntilAsync(() => (bool?)app.Factory("alex")?["online"] == true, "alex showed online");
        Assert.NotNull((string?)app.Factory("alex")!["last_seen"]);
        Assert.False((bool)app.Factory("alex")!["stopped"]!);
        Assert.Null(app.Factory("sam")!["online"]);  // never heard from: unknown, not offline
    }

    [Fact]
    public async Task A_clean_stop_shows_stopped_right_away_and_only_for_that_factory()
    {
        await using var app = new ReaderAppFactory();
        app.Jira.Tickets = [CountingJira.Ticket("PROJ-1", "alex"), CountingJira.Ticket("PROJ-2", "sam")];
        var client = app.CreateClient();
        await client.SendAsync(ReaderAppFactory.Beat());
        await client.SendAsync(ReaderAppFactory.Beat("sam", ReaderAppFactory.SamKey));
        await ReaderAppFactory.WaitUntilAsync(() => (bool?)app.Factory("sam")?["online"] == true && (bool?)app.Factory("alex")?["online"] == true, "both showed online");

        var answer = await client.SendAsync(ReaderAppFactory.Beat(stopped: true));

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await ReaderAppFactory.WaitUntilAsync(() => (bool?)app.Factory("alex")?["stopped"] == true, "alex showed stopped", seconds: 5);
        Assert.False((bool)app.Factory("alex")!["online"]!);
        Assert.True((bool)app.Factory("sam")!["online"]!);
        Assert.False((bool)app.Factory("sam")!["stopped"]!);
    }

    [Fact]
    public async Task A_steady_heartbeat_asks_for_no_rebuild_of_its_own()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();
        await client.SendAsync(ReaderAppFactory.Beat());
        await ReaderAppFactory.WaitUntilAsync(() => app.Jira.Calls == 1, "the first heartbeat's rebuild ran");

        foreach (var _ in Enumerable.Range(0, 5))
        {
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(ReaderAppFactory.Beat())).StatusCode);
        }

        await Task.Delay(800);
        Assert.Equal(1, app.Jira.Calls);  // the tick writes those into the snapshot
        Assert.False(app.Services.GetRequiredService<FactoryRegistry>().All()["alex"].Stopped);
    }

    [Theory]
    [InlineData("alex", null)]
    [InlineData("alex", "")]
    [InlineData("alex", "SENTINEL-not-anyones-key-00")]
    [InlineData("alex", ReaderAppFactory.SamKey)]        // another factory's key
    [InlineData("alex", ReaderAppFactory.DoorbellKey)]   // the doorbell's key is not a factory's
    [InlineData("kim", ReaderAppFactory.AlexKey)]        // a factory nobody issued a key for
    public async Task A_heartbeat_without_that_factorys_key_is_refused_and_notes_nothing(string factory, string? key)
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        var answer = await client.SendAsync(ReaderAppFactory.Beat(factory, key, stopped: true));

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        Assert.Empty(app.Services.GetRequiredService<FactoryRegistry>().All());
        await Task.Delay(500);
        Assert.Equal(0, app.Jira.Calls);
    }

    [Fact]
    public async Task A_refused_factory_stops_no_other()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(ReaderAppFactory.Beat("alex", "SENTINEL-not-anyones-key-00"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(ReaderAppFactory.Beat("sam", ReaderAppFactory.SamKey))).StatusCode);
        Assert.Equal(["sam"], app.Services.GetRequiredService<FactoryRegistry>().All().Keys);
    }

    [Fact]
    public async Task No_key_reaches_a_log_whether_it_was_right_or_wrong()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        await client.SendAsync(ReaderAppFactory.Beat());
        await client.SendAsync(ReaderAppFactory.Beat("alex", "SENTINEL-not-anyones-key-00"));
        await client.SendAsync(ReaderAppFactory.Beat("kim", ReaderAppFactory.SamKey));
        await client.SendAsync(ReaderAppFactory.Beat(body: """{"factory":"alex","format":2,"note":"SENTINEL-in-the-body"}"""));
        await ReaderAppFactory.WaitUntilAsync(() => app.Store.Writes.Count >= 1, "the rebuild wrote");

        var logs = app.AllLogText();
        Assert.Contains("Heartbeat refused for alex", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL", Encoding.UTF8.GetString(app.Store.Data!), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""not json""")]
    [InlineData("""[]""")]
    [InlineData("""{"format":1}""")]
    [InlineData("""{"factory":"","format":1}""")]
    [InlineData("""{"factory":"../alex","format":1}""")]
    [InlineData("""{"factory":7,"format":1}""")]
    [InlineData("""{"factory":"alex"}""")]
    [InlineData("""{"factory":"alex","format":2}""")]
    [InlineData("""{"factory":"alex","format":"1"}""")]
    [InlineData("""{"factory":"alex","format":1,"stopped":"yes"}""")]
    [InlineData("""{"factory":"alex","format":1,"at":"yesterday"}""")]
    [InlineData("""{"factory":"alex","format":1,"at":1766253600}""")]
    public async Task A_body_that_is_not_a_heartbeat_is_a_400_that_notes_nothing(string body)
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        var answer = await client.SendAsync(ReaderAppFactory.Beat(body: body));

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Empty(app.Services.GetRequiredService<FactoryRegistry>().All());
    }

    [Fact]
    public async Task What_is_wrong_with_a_body_is_told_only_to_the_factory_itself()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();
        const string body = """{"factory":"alex","format":2}""";

        var stranger = await client.SendAsync(ReaderAppFactory.Beat(key: "SENTINEL-not-anyones-key-00", body: body));
        var alex = await client.SendAsync(ReaderAppFactory.Beat(body: body));

        Assert.Equal(HttpStatusCode.Unauthorized, stranger.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, alex.StatusCode);
        Assert.Contains("format must be 1", await alex.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_body_too_big_to_be_a_heartbeat_is_refused_unread()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();
        var body = $$"""{"factory":"alex","format":1,"padding":"{{new string('x', RecordHeartbeatEndpoint.BodyLimit)}}"}""";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(ReaderAppFactory.Beat(body: body))).StatusCode);
    }

    [Theory]
    [InlineData("""{"factory":"alex","format":1}""", "alex", false)]
    [InlineData("""{"factory":"Team A.1_x-y","format":1.0,"at":"2026-12-20T18:00:00Z","stopped":true,"later":"ignored"}""", "Team A.1_x-y", true)]
    public void A_heartbeat_needs_only_its_factory_and_format_and_ignores_what_it_does_not_know(string body, string factory, bool stopped)
        => Assert.Equal((factory, stopped, null), RecordHeartbeatEndpoint.Read(Encoding.UTF8.GetBytes(body)));
}
