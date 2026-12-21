using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Domain.Tickets;

namespace NNA.Engineering.TeamFloor.Domain.Tests;

public class WritePolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(50);

    private static TeamSnapshot Snap(DateTimeOffset at, string stage = "build") =>
        SnapshotBuilder.Build([new TicketRecord("PROJ-1", "a", "x", Json.Property(("stage", $"\"{stage}\"")))], "https://s", at);

    [Fact]
    public void Nothing_stored_is_written() => WritePolicy.ShouldWrite(Snap(T0), null, T0, Heartbeat).ShouldBeTrue();

    [Fact]
    public void A_change_is_written_at_once() =>
        WritePolicy.ShouldWrite(Snap(T0.AddSeconds(3), "gate"), Snap(T0), T0.AddSeconds(3), Heartbeat).ShouldBeTrue();

    [Theory]
    [InlineData(0, false)]
    [InlineData(20, false)]
    [InlineData(49, false)]
    [InlineData(50, true)]
    [InlineData(600, true)]
    [InlineData(-5, true)]
    public void The_same_content_is_written_again_only_once_the_stored_one_is_a_heartbeat_old_or_from_the_future(int ageSeconds, bool write)
    {
        var now = T0.AddSeconds(ageSeconds);
        WritePolicy.ShouldWrite(Snap(now), Snap(T0), now, Heartbeat).ShouldBe(write);
    }

    [Fact]
    public void Clearing_an_error_is_a_change()
    {
        var stored = Snap(T0).WithReaderError("rate limited", T0);
        WritePolicy.ShouldWrite(Snap(T0.AddSeconds(1)), stored, T0.AddSeconds(1), Heartbeat).ShouldBeTrue();
    }

    [Fact]
    public void An_error_keeps_the_jobs_and_the_time_the_trouble_began()
    {
        var good = Snap(T0);
        var first = good.WithReaderError("Jira answered with an error", T0.AddMinutes(1));
        var second = first.WithReaderError("Jira could not be reached", T0.AddMinutes(2));
        second.Jobs.ShouldBe(good.Jobs);
        second.GeneratedAt.ShouldBe(T0.AddMinutes(2));
        second.ReaderError.ShouldBe(new ReaderError(T0.AddMinutes(1), "Jira could not be reached"));
    }
}
