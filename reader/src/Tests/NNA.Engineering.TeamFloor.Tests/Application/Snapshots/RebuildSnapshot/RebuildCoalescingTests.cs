using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Tests.Support;
using Wolverine;
using Rebuild = NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot.RebuildSnapshot;

namespace NNA.Engineering.TeamFloor.Tests.Application.Snapshots.RebuildSnapshot;

/// <summary>
/// Doorbells and ticks through the real Wolverine queue: bursts make one rebuild, and rebuilds never
/// overlap. Ported from <c>Doorbells</c>, which tested the Python reader's debounce window.
/// </summary>
public sealed class RebuildCoalescingTests
{
    [Fact]
    public async Task Ten_rings_inside_the_delay_make_one_rebuild()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();

        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.SendAsync(ReaderAppFactory.Ring())));

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.Accepted, a.StatusCode));
        await ReaderAppFactory.WaitUntilAsync(() => app.Jira.Calls >= 1, "the rebuild ran");
        await Task.Delay(1500);
        Assert.Equal(1, app.Jira.Calls);
    }

    [Fact]
    public async Task A_ring_during_a_rebuild_makes_exactly_one_more_and_they_never_overlap()
    {
        await using var app = new ReaderAppFactory();
        var client = app.CreateClient();
        app.Jira.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await client.SendAsync(ReaderAppFactory.Ring());
        await app.Jira.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));  // the first rebuild is reading Jira now
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await client.SendAsync(ReaderAppFactory.Ring());
        }

        await Task.Delay(1000);  // past the delay: the late rings are queued behind the running rebuild
        app.Jira.Hold.SetResult();
        await ReaderAppFactory.WaitUntilAsync(() => app.Jira.Calls >= 2, "the late rings' rebuild ran");
        await Task.Delay(1000);

        Assert.Equal((2, 1), (app.Jira.Calls, app.Jira.MostAtOnce));
    }

    [Fact]
    public async Task Rebuilds_never_overlap()
    {
        await using var app = new ReaderAppFactory();
        _ = app.CreateClient();
        var bus = app.Services.GetRequiredService<IMessageBus>();

        // Requested "later" than any read, so none is covered and all five run.
        foreach (var _ in Enumerable.Range(0, 5))
        {
            await bus.PublishAsync(new Rebuild(DateTimeOffset.MaxValue, RebuildTrigger.Tick));
        }

        await ReaderAppFactory.WaitUntilAsync(() => app.Jira.Calls >= 5, "five rebuilds ran");
        Assert.Equal(1, app.Jira.MostAtOnce);
    }

    [Fact]
    public async Task A_rebuild_that_throws_does_not_jam_the_queue()
    {
        await using var app = new ReaderAppFactory();
        _ = app.CreateClient();
        var bus = app.Services.GetRequiredService<IMessageBus>();
        app.Jira.ThrowNext = new InvalidOperationException("something nobody expected");

        await bus.PublishAsync(new Rebuild(DateTimeOffset.MaxValue, RebuildTrigger.Tick));
        await ReaderAppFactory.WaitUntilAsync(() => app.Jira.Calls >= 1, "the failing rebuild ran");
        await bus.PublishAsync(new Rebuild(DateTimeOffset.MaxValue, RebuildTrigger.Tick));
        await ReaderAppFactory.WaitUntilAsync(() => app.Store.Writes.Count >= 1, "the next rebuild wrote");

        Assert.Equal(2, app.Jira.Calls);  // discarded, not retried
    }

    [Fact]
    public void A_read_covers_what_was_requested_before_it_started()
    {
        var tracker = new RebuildTracker();
        Assert.False(tracker.Covers(TestData.Now));

        tracker.ReadStarting(TestData.Now);

        Assert.True(tracker.Covers(TestData.Now.AddTicks(-1)));
        Assert.False(tracker.Covers(TestData.Now));
        Assert.False(tracker.Covers(TestData.Now.AddSeconds(1)));
    }
}
