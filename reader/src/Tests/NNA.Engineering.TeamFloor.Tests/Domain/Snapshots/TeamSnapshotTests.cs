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
