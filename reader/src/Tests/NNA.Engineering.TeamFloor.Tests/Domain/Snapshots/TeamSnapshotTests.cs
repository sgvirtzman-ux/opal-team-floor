using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Tests.Support;

// Not "Tests.Domain": that would hide the Domain project's namespace from the other tests.
namespace NNA.Engineering.TeamFloor.Tests.DomainModel.Snapshots;

/// <summary>The snapshot's own rules, with no Jira, no store and no JSON.</summary>
public sealed class TeamSnapshotTests
{
    private static readonly DateTimeOffset Now = TestData.Now;

    [Fact]
    public void Create_orders_the_jobs_and_lists_each_factory_once()
    {
        var snapshot = TeamSnapshot.Create([Job("sam", "PROJ-2"), Job("ana", "PROJ-9"), Job("sam", "PROJ-1")], SkippedCounts.None, Now);

        Assert.Equal(["PROJ-9", "PROJ-1", "PROJ-2"], snapshot.Jobs.Select(j => j.Key));
        Assert.Equal(["ana", "sam"], snapshot.Factories.Keys);
        Assert.All(snapshot.Factories.Values, status => Assert.Equal(FactoryStatus.Unknown, status));
        Assert.Equal((SnapshotFormat.Current, Now, null), (snapshot.Format, snapshot.GeneratedAt, snapshot.ReaderError));
    }

    [Fact]
    public void A_reader_error_keeps_the_jobs_and_the_time_the_trouble_began()
    {
        var good = TeamSnapshot.Create([Job("sam", "PROJ-1")], SkippedCounts.None, Now);

        var first = good.WithReaderError("rate limited", Now.AddMinutes(1));
        var second = first.WithReaderError("Jira could not be reached", Now.AddMinutes(2));

        Assert.Same(good.Jobs, second.Jobs);
        Assert.Equal(Now.AddMinutes(2), second.GeneratedAt);
        Assert.Equal(new ReaderError(Now.AddMinutes(1), "Jira could not be reached"), second.ReaderError);
    }

    [Fact]
    public void A_reader_error_with_no_known_start_starts_now()
    {
        var stored = TeamSnapshot.Empty(Now) with { ReaderError = new ReaderError(default, "rate limited") };

        Assert.Equal(Now.AddMinutes(1), stored.WithReaderError("rate limited", Now.AddMinutes(1)).ReaderError!.At);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(49, true)]
    [InlineData(50, false)]
    [InlineData(-1, false)]  // made in the future: a clock moved, so don't trust its age
    public void It_is_young_until_the_heartbeat(int ageSeconds, bool young)
        => Assert.Equal(young, TeamSnapshot.Empty(Now).IsYoungerThan(TimeSpan.FromSeconds(50), Now.AddSeconds(ageSeconds)));

    [Fact]
    public void Same_content_ignores_when_it_was_made_and_compares_lists_by_what_they_hold()
    {
        var a = TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["ui"], review: "PASS")], SkippedCounts.None, Now);
        var b = TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["ui"], review: "PASS")], SkippedCounts.None, Now.AddMinutes(5));

        Assert.True(a.HasSameContentAs(b));
        Assert.False(a.HasSameContentAs(null));
    }

    [Fact]
    public void Any_other_difference_is_a_change()
    {
        var a = TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["ui"], review: "PASS")], SkippedCounts.None, Now);

        Assert.False(a.HasSameContentAs(TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["api"], review: "PASS")], SkippedCounts.None, Now)));
        Assert.False(a.HasSameContentAs(TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["ui"], review: "FAIL")], SkippedCounts.None, Now)));
        Assert.False(a.HasSameContentAs(TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["ui"], review: "PASS", stage: "gate")], SkippedCounts.None, Now)));
        Assert.False(a.HasSameContentAs(TeamSnapshot.Create([Job("sam", "PROJ-1", surfaces: ["ui"], review: "PASS")], new SkippedCounts(0, 1, 0), Now)));
        Assert.False(a.HasSameContentAs(a.WithReaderError("rate limited", Now)));
        Assert.False(a.HasSameContentAs(TeamSnapshot.Empty(Now)));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(180, true)]
    [InlineData(181, false)]
    [InlineData(-30, true)]  // heard "in the future": another instance's clock is a little ahead
    public void A_factory_is_online_for_three_minutes_after_its_last_word(int secondsAgo, bool online)
    {
        var heard = new Dictionary<string, FactoryHeartbeat> { ["sam"] = new(Now.AddSeconds(-secondsAgo), Stopped: false) };

        var status = Floor().WithLiveness(heard, TimeSpan.FromMinutes(3), Now).Factories["sam"];

        Assert.Equal(new FactoryStatus(Now.AddSeconds(-secondsAgo), online, null), status);
    }

    [Fact]
    public void A_stopped_factory_is_offline_however_recent_and_one_never_heard_from_is_unknown()
    {
        var heard = new Dictionary<string, FactoryHeartbeat> { ["sam"] = new(Now, Stopped: true), ["kim"] = new(Now, Stopped: false) };

        var marked = Floor().WithLiveness(heard, TimeSpan.FromMinutes(3), Now);

        Assert.Equal(new FactoryStatus(Now, false, null, Stopped: true), marked.Factories["sam"]);
        Assert.Equal(FactoryStatus.Unknown, marked.Factories["ana"]);
        Assert.Equal(["ana", "sam"], marked.Factories.Keys);  // kim has no job: not listed
    }

    [Fact]
    public void Liveness_is_worked_out_afresh_each_time_and_keeps_a_factorys_color()
    {
        var floor = Floor();
        var colored = floor with { Factories = new Dictionary<string, FactoryStatus> { ["ana"] = new(Now, true, "#123456"), ["sam"] = new(Now, false, null, Stopped: true) } };

        var marked = colored.WithLiveness(new Dictionary<string, FactoryHeartbeat>(), TimeSpan.FromMinutes(3), Now);

        Assert.Equal(new FactoryStatus(null, null, "#123456"), marked.Factories["ana"]);
        Assert.Equal(FactoryStatus.Unknown, marked.Factories["sam"]);
        Assert.Same(floor.Jobs, marked.Jobs);
    }

    [Fact]
    public void Its_heartbeats_are_the_factories_with_a_last_seen()
    {
        var stored = Floor() with
        {
            Factories = new Dictionary<string, FactoryStatus>
            {
                ["ana"] = new(Now, true, null),
                ["sam"] = new(Now.AddMinutes(-9), false, null, Stopped: true),
                ["kim"] = FactoryStatus.Unknown,
                ["lee"] = new(default(DateTimeOffset), true, null),  // a stored time that wasn't one
                ["pat"] = null!,
            },
        };

        Assert.Equal(
            [new("ana", new FactoryHeartbeat(Now, false)), new("sam", new FactoryHeartbeat(Now.AddMinutes(-9), true))],
            stored.Heartbeats().OrderBy(h => h.Key).ToArray());
        Assert.Empty((stored with { Factories = null! }).Heartbeats());
    }

    [Fact]
    public void A_change_in_who_is_online_is_a_change()
    {
        var floor = Floor();
        var online = floor.WithLiveness(new Dictionary<string, FactoryHeartbeat> { ["sam"] = new(Now, false) }, TimeSpan.FromMinutes(3), Now);

        Assert.False(floor.HasSameContentAs(online));
        Assert.True(online.HasSameContentAs(online.WithLiveness(new Dictionary<string, FactoryHeartbeat> { ["sam"] = new(Now, false) }, TimeSpan.FromMinutes(3), Now.AddMinutes(1))));
        Assert.False(online.HasSameContentAs(online.WithLiveness(new Dictionary<string, FactoryHeartbeat> { ["sam"] = new(Now, false) }, TimeSpan.FromMinutes(3), Now.AddMinutes(4))));
    }

    private static TeamSnapshot Floor()
        => TeamSnapshot.Create([Job("sam", "PROJ-1"), Job("ana", "PROJ-2")], SkippedCounts.None, Now);

    private static TeamJob Job(string factory, string key, string[]? surfaces = null, string? review = null, string stage = "build")
        => new(
            factory,
            key,
            "a summary",
            $"https://jira.test/browse/{key}",
            "In Progress",
            new JobDetails(
                1, factory, null, "001-job", null, "code", stage, 1, 3, "low",
                surfaces ?? [],
                null,
                review is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["ux"] = review },
                null, 0.5, null, null, null, null));
}
