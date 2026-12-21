using NNA.Engineering.TeamFloor.Application.Abstractions;

namespace NNA.Engineering.TeamFloor.Infrastructure.Ledger;

/// <summary>
/// The ledger in the app's own memory. One instance of the app is the design; the conditional write keeps
/// a second one from doing harm, it just coalesces less.
/// </summary>
internal sealed class InMemoryRebuildLedger : IRebuildLedger
{
    private readonly Lock _lock = new();
    private DateTimeOffset? _lastReadStartedAt;
    private RebuildRecord? _last;
    private DateTimeOffset? _lastWrittenAt;

    public DateTimeOffset? LastReadStartedAt
    {
        get
        {
            lock (_lock)
            {
                return _lastReadStartedAt;
            }
        }
    }

    public LedgerState Current
    {
        get
        {
            lock (_lock)
            {
                return new LedgerState(_last, _lastWrittenAt);
            }
        }
    }

    public void ReadStarted(DateTimeOffset at)
    {
        lock (_lock)
        {
            _lastReadStartedAt = at;
        }
    }

    public void Record(RebuildRecord record)
    {
        lock (_lock)
        {
            _last = record;
            if (record.Wrote)
            {
                _lastWrittenAt = record.At;
            }
        }
    }
}
