using System.Text.Json.Nodes;
using Alba;

namespace NNA.Engineering.TeamFloor.Reader.Tests;

/// <summary>The whole app, through HTTP and the message bus, with Jira and storage faked.</summary>
public sealed class HostTests : IAsyncLifetime
{
    private readonly CountingTicketSource _tickets = new();
    private readonly MemoryStore _store = new();
    private IAlbaHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await Host.Start(_tickets, _store);
        await Host.Until(() => _store.Snapshot is not null, what: "the start-up rebuild");
        await Host.Settled(_tickets, 0.5);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public void It_rebuilds_once_at_start_up_without_being_asked()
    {
        _tickets.Searches.ShouldBe(1);
        _store.Snapshot!.Jobs.Single().Key.ShouldBe("PROJ-1");
    }

    [Fact]
    public async Task Health_is_open() => await _host.Scenario(s =>
    {
        s.Get.Url("/health");
        s.StatusCodeShouldBe(200);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    [InlineData(Host.Key + "x")]
    public async Task The_doorbell_needs_the_key(string? key)
    {
        await _host.Scenario(s =>
        {
            s.Post.Url("/doorbell");
            if (key is not null)
            {
                s.WithRequestHeader("X-Doorbell-Key", key);
            }
            s.StatusCodeShouldBe(401);
        });
        await Host.Settled(_tickets, 1.5);
        _tickets.Searches.ShouldBe(1);
    }

    [Fact]
    public async Task The_doorbell_answers_202_at_once_and_the_rebuild_follows_after_the_settle_delay()
    {
        var rang = DateTime.UtcNow;
        await Ring();
        (DateTime.UtcNow - rang).TotalSeconds.ShouldBeLessThan(0.5);
        _tickets.Searches.ShouldBe(1);
        await Host.Until(() => _tickets.Searches == 2, what: "the doorbell's rebuild");
        (DateTime.UtcNow - rang).TotalSeconds.ShouldBeGreaterThanOrEqualTo(0.9);
    }

    [Fact]
    public async Task Ten_doorbells_at_once_read_jira_once()
    {
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Ring()));
        await Host.Until(() => _tickets.Searches > 1, what: "the doorbells' rebuild");
        await Host.Settled(_tickets);
        (_tickets.Searches - 1).ShouldBeInRange(1, 2);
        _tickets.MostAtOnce.ShouldBe(1);
    }

    [Fact]
    public async Task A_doorbell_during_a_read_causes_exactly_one_more_and_reads_never_overlap()
    {
        _tickets.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Ring();
        await Host.Until(() => _tickets.Running == 1, what: "the first read to start");
        await Ring();
        await Ring();
        await Task.Delay(1500, TestContext.Current.CancellationToken); // both are delivered, and wait behind the read
        _tickets.Gate.SetResult();
        await Host.Settled(_tickets);
        (_tickets.Searches - 1).ShouldBe(2);
        _tickets.MostAtOnce.ShouldBe(1);
    }

    [Fact]
    public async Task A_rebuild_that_crashes_doesnt_jam_the_doorbell()
    {
        _tickets.CrashNext = true;
        await Ring();
        await Host.Until(() => _tickets.Searches == 2 && !_tickets.CrashNext, what: "the crashing rebuild");
        await Ring();
        await Host.Until(() => _tickets.Searches == 3, what: "the rebuild after the crash");
        await Host.Until(() => _tickets.Running == 0, what: "it to finish");
    }

    [Fact]
    public async Task Status_needs_the_key_and_shows_the_last_rebuild()
    {
        await _host.Scenario(s =>
        {
            s.Get.Url("/status");
            s.StatusCodeShouldBe(401);
        });
        var result = await _host.Scenario(s =>
        {
            s.Get.Url("/status");
            s.WithRequestHeader("X-Doorbell-Key", Host.Key);
            s.StatusCodeShouldBe(200);
        });
        var body = JsonNode.Parse(await result.ReadAsTextAsync())!;
        ((string)body["reader"]!["lastOutcome"]!).ShouldBe("Written");
        ((int)body["reader"]!["jobs"]!).ShouldBe(1);
        ((string?)body["version"]).ShouldNotBeNullOrEmpty();
        body.ToJsonString().ShouldNotContain("SENTINEL");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/swagger")]
    [InlineData("/openapi/v1.json")]
    public async Task There_are_no_other_routes(string url) => await _host.Scenario(s =>
    {
        s.Get.Url(url);
        s.StatusCodeShouldBe(404);
    });

    [Fact]
    public async Task The_doorbell_takes_no_get() => await _host.Scenario(s =>
    {
        s.Get.Url("/doorbell");
        s.StatusCodeShouldBe(405);
    });

    [Fact]
    public async Task A_big_request_is_refused() => await _host.Scenario(s =>
    {
        s.Post.Text(new string('x', 2000)).ToUrl("/doorbell");
        s.WithRequestHeader("X-Doorbell-Key", Host.Key);
        s.StatusCodeShouldBe(413);
    });

    private Task Ring() => _host.Scenario(s =>
    {
        s.Post.Url("/doorbell");
        s.WithRequestHeader("X-Doorbell-Key", Host.Key);
        s.StatusCodeShouldBe(202);
    });
}
