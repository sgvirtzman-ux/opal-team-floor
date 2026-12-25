using NNA.Engineering.TeamFloor.Domain.Snapshots;

namespace NNA.Engineering.TeamFloor.Application.Factories;

/// <summary>
/// When each factory was last heard from. It lives in memory: each rebuild writes it into the
/// snapshot, and a reader that has just started learns it back from the stored snapshot, so there
/// is no other store. What a restart can lose is the last minute, and the next heartbeat brings it back.
/// </summary>
public sealed class FactoryRegistry
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, FactoryHeartbeat> _heard = new(StringComparer.Ordinal);

    /// <summary>
    /// Notes a heartbeat. True when it changes what the floor shows for this factory: its first
    /// word, a stop, a start after a stop, or a return after being offline.
    /// </summary>
    public bool Record(string factory, FactoryHeartbeat beat, TimeSpan offlineAfter)
    {
        ArgumentNullException.ThrowIfNull(beat);

        // To the second, as the snapshot writes it: a factory that says nothing new then reads back the same.
        var at = beat.At.ToUniversalTime();
        beat = beat with { At = new DateTimeOffset(at.Ticks - (at.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero) };
        lock (_gate)
        {
            _heard.TryGetValue(factory, out var earlier);
            _heard[factory] = beat;
            return earlier is null || earlier.Stopped != beat.Stopped || beat.At - earlier.At > offlineAfter;
        }
    }

    /// <summary>Takes in what a stored snapshot recorded, where that is later than what is known here.</summary>
    public void Remember(IEnumerable<KeyValuePair<string, FactoryHeartbeat>> stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        lock (_gate)
        {
            foreach (var (factory, beat) in stored)
            {
                if (beat.IsNewerThan(_heard.GetValueOrDefault(factory)))
                {
                    _heard[factory] = beat;
                }
            }
        }
    }

    /// <summary>Every factory heard from, as of now.</summary>
    public IReadOnlyDictionary<string, FactoryHeartbeat> All()
    {
        lock (_gate)
        {
            return new Dictionary<string, FactoryHeartbeat>(_heard, StringComparer.Ordinal);
        }
    }
}
