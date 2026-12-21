using NNA.Engineering.TeamFloor.Application.Abstractions;
using NNA.Engineering.TeamFloor.Application.Features.ReaderStatus;

namespace NNA.Engineering.TeamFloor.Application.Tests;

public class GetReaderStatusTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Before_any_rebuild_everything_is_unknown() =>
        GetReaderStatusHandler.Handle(new GetReaderStatus(), new FakeLedger()).ShouldBe(new ReaderStatusView(null, null, null, null, null, null, null));

    [Fact]
    public void It_shows_the_last_rebuild_and_the_last_write()
    {
        var ledger = new FakeLedger();
        ledger.Record(new(RebuildOutcome.Written, T0, true, 3, 2, null, null));
        ledger.Record(new(RebuildOutcome.TicketSourceFailed, T0.AddMinutes(1), true, 3, 2, "rate limited", T0.AddMinutes(1)));
        ledger.Record(new(RebuildOutcome.Unchanged, T0.AddMinutes(2), false, 3, 2, null, null));
        GetReaderStatusHandler.Handle(new GetReaderStatus(), ledger)
            .ShouldBe(new ReaderStatusView("Unchanged", T0.AddMinutes(2), T0.AddMinutes(1), null, null, 3, 2));
    }
}
