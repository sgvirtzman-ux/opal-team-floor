using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NNA.Engineering.TeamFloor.Application;
using NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Reader.Ticking;

namespace NNA.Engineering.TeamFloor.Reader.Tests;

public class TickerTests
{
    private sealed class Requests : IRebuildRequester
    {
        public List<RebuildSnapshot> Seen { get; } = [];

        public bool FailNext { get; set; }

        public Task RequestAsync(RebuildSnapshot request, CancellationToken cancellationToken)
        {
            lock (Seen)
            {
                if (FailNext)
                {
                    FailNext = false;
                    throw new InvalidOperationException("bus down");
                }
                Seen.Add(request);
            }
            return Task.CompletedTask;
        }

        public int Count
        {
            get
            {
                lock (Seen)
                {
                    return Seen.Count;
                }
            }
        }
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationTokenSource Started { get; } = new();

        public CancellationToken ApplicationStarted => Started.Token;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task It_asks_once_the_app_has_started_then_every_tick_even_after_a_failure()
    {
        var clock = new FakeTimeProvider(T0);
        var requests = new Requests();
        var lifetime = new Lifetime();
        using var ticker = new RebuildTicker(requests, clock, Options.Create(new ReaderOptions { TickSeconds = 60 }), lifetime, NullLogger<RebuildTicker>.Instance);
        await ticker.StartAsync(TestContext.Current.CancellationToken);

        await Task.Delay(100, TestContext.Current.CancellationToken);
        requests.Count.ShouldBe(0); // not before the app has started

        await lifetime.Started.CancelAsync();
        await Host.Until(() => requests.Count == 1, what: "the start-up tick");

        requests.FailNext = true;
        clock.Advance(TimeSpan.FromSeconds(60)); // this one fails
        await Task.Delay(100, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(60));
        await Host.Until(() => requests.Count == 2, what: "the tick after a failure");
        clock.Advance(TimeSpan.FromSeconds(59));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        requests.Count.ShouldBe(2);
        clock.Advance(TimeSpan.FromSeconds(1));
        await Host.Until(() => requests.Count == 3, what: "the next tick");

        requests.Seen.ShouldAllBe(r => r.Reason == RebuildReason.Tick);
        requests.Seen.Select(r => r.RequestedAt).ShouldBe([T0, T0.AddSeconds(120), T0.AddSeconds(180)]);
        await ticker.StopAsync(TestContext.Current.CancellationToken);
    }
}
