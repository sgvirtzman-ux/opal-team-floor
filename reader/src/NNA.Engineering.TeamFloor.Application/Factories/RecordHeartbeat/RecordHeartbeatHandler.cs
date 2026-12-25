using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using Rebuild = NNA.Engineering.TeamFloor.Application.Snapshots.RebuildSnapshot.RebuildSnapshot;

namespace NNA.Engineering.TeamFloor.Application.Factories.RecordHeartbeat;

/// <summary>
/// Notes the heartbeat in the <see cref="FactoryRegistry"/>. The next rebuild writes it into the
/// snapshot; when the heartbeat changes what the floor shows (a stop, a first word, a return),
/// this asks for that rebuild now instead of waiting for the tick.
/// </summary>
public sealed class RecordHeartbeatHandler(FactoryRegistry registry, IOptions<SnapshotOptions> options)
{
    /// <summary>Wolverine's entry point. What it returns is published: a rebuild, or nothing.</summary>
    public Rebuild? Handle(RecordHeartbeat message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var changed = registry.Record(
            message.Factory,
            new FactoryHeartbeat(message.ReceivedAt, message.Stopped),
            TimeSpan.FromSeconds(options.Value.OfflineAfterSeconds));
        return changed ? new Rebuild(message.ReceivedAt, RebuildTrigger.Heartbeat) : null;
    }
}
