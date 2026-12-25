using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Factories;

/// <summary>What the reader remembers of each factory, and which heartbeats are news.</summary>
public sealed class FactoryRegistryTests
{
    private static readonly DateTimeOffset Now = TestData.Now;
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);

    private readonly FactoryRegistry _registry = new();

    [Fact]
    public void A_first_word_a_stop_a_restart_and_a_return_are_news_and_a_steady_beat_is_not()
    {
        Assert.True(Beat(0));                   // the first word
        Assert.False(Beat(60));                 // still here
        Assert.False(Beat(240));                // exactly three minutes on: not yet offline
        Assert.True(Beat(421));                 // back after more than three minutes
        Assert.True(Beat(430, stopped: true));  // a clean stop
        Assert.False(Beat(431, stopped: true)); // said twice
        Assert.True(Beat(440));                 // started again
    }

    [Fact]
    public void One_factory_is_no_news_about_another()
    {
        Beat(0);

        Assert.True(_registry.Record("sam", new FactoryHeartbeat(Now, false), ThreeMinutes));
        Assert.Equal(["alex", "sam"], _registry.All().Keys.Order());
    }

    [Fact]
    public void A_heartbeat_is_kept_to_the_second_as_the_snapshot_writes_it()
    {
        _registry.Record("alex", new FactoryHeartbeat(Now.AddMilliseconds(750).ToOffset(TimeSpan.FromHours(2)), false), ThreeMinutes);

        Assert.Equal(new FactoryHeartbeat(Now, false), _registry.All()["alex"]);
        Assert.Equal(TimeSpan.Zero, _registry.All()["alex"].At.Offset);
    }

    [Fact]
    public void A_stored_snapshot_teaches_only_what_is_later_than_what_is_known()
    {
        Beat(60);

        _registry.Remember([
            new("alex", new FactoryHeartbeat(Now, true)),                  // older than what was heard here: ignored
            new("sam", new FactoryHeartbeat(Now.AddSeconds(30), true)),    // never heard here: taken
        ]);
        Assert.Equal(new FactoryHeartbeat(Now.AddSeconds(60), false), _registry.All()["alex"]);
        Assert.Equal(new FactoryHeartbeat(Now.AddSeconds(30), true), _registry.All()["sam"]);

        _registry.Remember([new("alex", new FactoryHeartbeat(Now.AddSeconds(90), true))]);  // another instance heard the stop
        Assert.True(_registry.All()["alex"].Stopped);
    }

    private bool Beat(int seconds, bool stopped = false)
        => _registry.Record("alex", new FactoryHeartbeat(Now.AddSeconds(seconds), stopped), ThreeMinutes);
}
